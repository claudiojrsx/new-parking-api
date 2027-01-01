using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Traffic;

/// <summary>
/// Trânsito via TomTom (Traffic API + Routing API clássicas), com a
/// chave só no servidor (TomTom:ApiKey / TomTom__ApiKey):
/// - Tile de fluxo: {BaseUrl}/traffic/map/4/tile/flow/relative0/{z}/{x}/{y}.png
///   (relative0 = velocidade atual relativa ao fluxo livre, o estilo
///   recomendado para sobrepor no mapa).
/// - Tile de incidentes: {BaseUrl}/traffic/map/4/tile/incidents/s3/{z}/{x}/{y}.png
///   (s3 = magnitude do atraso com ícones de incidente).
/// - Tempo de carro: {BaseUrl}/routing/1/calculateRoute/{origem}:{destino}/json
///   com traffic=true, travelMode=car, routeType=fastest e
///   routeRepresentation=summaryOnly (só o resumo: tempo, atraso e
///   distância — sem geometria, resposta pequena e cota igual).
/// - Rota: o mesmo calculateRoute sem summaryOnly (geometria) e com
///   instructionsType=text&amp;language=pt-BR (passo a passo das
///   manobras em português brasileiro, na mesma chamada — sem custo
///   extra de cota).
/// - Raio de alcance: {BaseUrl}/routing/1/calculateReachableRange/
///   {origem}/json com timeBudgetInSec (5/10/15 min), traffic=true,
///   travelMode=car, routeType=fastest e smoothing=weak. Só carro:
///   a TomTom proíbe pedestrian/bicycle neste serviço.
///
/// Decisões fechadas da etapa:
/// - A chave vai só na query da chamada servidor→TomTom. Nunca é
///   logada (o log padrão do IHttpClientFactory é desligado no
///   registro porque ele logaria a URL com a chave), nunca volta em
///   resposta/erro e nunca chega ao front. Log daqui: só camada/tipo
///   de chamada, status HTTP e tipo do erro — sem URL, sem coordenada,
///   sem corpo da resposta.
/// - Cache em memória com teto de entradas: tiles ~2 min (teto 2.000)
///   e tempo de carro ~5 min por grade de 3 casas (teto 1.000). O
///   cache é estático porque o cliente tipado é transitório (handler
///   rotaciona pelo IHttpClientFactory). Um Lazy por chave: N pedidos
///   simultâneos no mesmo tile/grade disparam uma chamada só (sem
///   stampede queimando cota). Falha não é cacheada — a próxima
///   chamada tenta de novo. Ao passar do teto, vencidas saem primeiro
///   e depois as que vencem antes.
/// - Timeout curto por chamada (tile 5 s, rota 8 s; o HttpClient tem
///   teto de 10 s no registro): trânsito atrasado é pior que camada
///   escondida. A busca compartilhada não usa o token de quem pediu:
///   cancelar um pedido não derruba a busca dos outros.
/// - Corpo com teto de tamanho e, no tile, content-type de imagem:
///   base URL mal configurada apontando para outra coisa vira falha
///   graciosa (null), nunca um proxy aberto de conteúdo qualquer.
/// - Sem chave, nada aqui é chamado: Enabled=false e o serviço
///   responde 503 antes. Base URL inválida idem (null), sem derrubar
///   a API.
/// </summary>
public class TomTomTrafficProvider(HttpClient httpClient, TomTomOptions options,
    ILogger<TomTomTrafficProvider> logger) : ITrafficProvider
{
    private static readonly TimeSpan TileCacheTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DriveTimeCacheTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TileTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RouteTimeout = TimeSpan.FromSeconds(8);
    // Isócrona é cálculo mais pesado que rota: 9 s (teto do HttpClient
    // é 10 s no registro).
    private static readonly TimeSpan ReachableRangeTimeout = TimeSpan.FromSeconds(9);

    // Tetos de memória: tile PNG 256×256 real tem poucos KB (transparente
    // na maior parte); 2.000 tiles cobrem várias cidades/zooms por 2 min
    // sem crescer sem limite sob varredura de tiles.
    private const int MaxTileCacheEntries = 2000;
    private const int MaxDriveTimeCacheEntries = 1000;
    private const int MaxRouteCacheEntries = 500;
    private const int MaxReachableRangeCacheEntries = 500;
    // Teto de pontos da linha devolvida ao front (amostragem mantém
    // início/fim): rota longa da TomTom traz milhares de pontos e o
    // desenho no celular não precisa de todos.
    private const int MaxTileBytes = 512 * 1024;
    private const int MaxRouteBytes = 256 * 1024;
    // Geometria + passo a passo: teto maior que o da rota sem
    // instruções, ainda limitado contra corpo gigante da fonte.
    private const int MaxRouteGeometryBytes = 3 * 1024 * 1024;
    private const int MaxReachableRangeBytes = 2 * 1024 * 1024;
    private const int MaxRoutePoints = 1500;
    // Teto de manobras do passo a passo (rota urbana real fica muito
    // abaixo; rota de centenas de km truncaria no teto).
    private const int MaxRouteSteps = 500;
    // Teto de pontos do contorno da isócrona devolvido ao front.
    private const int MaxReachableRangePoints = 1000;

    private static readonly BoundedCache<byte[]> TileCache = new(MaxTileCacheEntries);
    private static readonly BoundedCache<PublicDriveTimeResponse> DriveTimeCache =
        new(MaxDriveTimeCacheEntries);
    private static readonly BoundedCache<PublicRouteResponse> RouteCache =
        new(MaxRouteCacheEntries);
    private static readonly BoundedCache<PublicReachableRangeResponse>
        ReachableRangeCache = new(MaxReachableRangeCacheEntries);

    public bool Enabled => options.Enabled;

    public Task<byte[]?> GetTileAsync(string layer, int zoom, int x, int y,
        CancellationToken cancellationToken = default) =>
        TileCache.GetOrFetchAsync(
            string.Create(CultureInfo.InvariantCulture, $"{layer}/{zoom}/{x}/{y}"),
            TileCacheTtl,
            () => FetchTileAsync(layer, zoom, x, y),
            cancellationToken);

    public Task<PublicDriveTimeResponse?> GetDriveTimeAsync(
        double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude,
        CancellationToken cancellationToken = default) =>
        DriveTimeCache.GetOrFetchAsync(
            string.Create(CultureInfo.InvariantCulture,
                $"{fromLatitude:F3},{fromLongitude:F3}:{toLatitude:F3},{toLongitude:F3}"),
            DriveTimeCacheTtl,
            () => FetchDriveTimeAsync(fromLatitude, fromLongitude,
                toLatitude, toLongitude),
            cancellationToken);

    public Task<PublicRouteResponse?> GetRouteAsync(
        double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude,
        CancellationToken cancellationToken = default) =>
        RouteCache.GetOrFetchAsync(
            string.Create(CultureInfo.InvariantCulture,
                $"{fromLatitude:F3},{fromLongitude:F3}:{toLatitude:F3},{toLongitude:F3}"),
            DriveTimeCacheTtl,
            () => FetchRouteAsync(fromLatitude, fromLongitude,
                toLatitude, toLongitude),
            cancellationToken);

    public Task<PublicReachableRangeResponse?> GetReachableRangeAsync(
        double latitude, double longitude, int minutes,
        CancellationToken cancellationToken = default) =>
        ReachableRangeCache.GetOrFetchAsync(
            string.Create(CultureInfo.InvariantCulture,
                $"car/{minutes}/{latitude:F3},{longitude:F3}"),
            DriveTimeCacheTtl,
            () => FetchReachableRangeAsync(latitude, longitude, minutes),
            cancellationToken);

    private async Task<byte[]?> FetchTileAsync(string layer, int zoom, int x, int y)
    {
        var baseUrl = NormalizeBaseUrl();
        if (baseUrl is null)
            return null;

        var style = layer == "flow" ? "flow/relative0" : "incidents/s3";
        var url = string.Create(CultureInfo.InvariantCulture,
            $"{baseUrl}/traffic/map/4/tile/{style}/{zoom}/{x}/{y}.png?key={Uri.EscapeDataString(options.ApiKey.Trim())}");

        var body = await FetchBytesAsync($"tile {layer}", url, TileTimeout,
            MaxTileBytes, expectImage: true);
        if (body is null || body.Length == 0)
            return null;
        return body;
    }

    private async Task<PublicDriveTimeResponse?> FetchDriveTimeAsync(
        double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude)
    {
        var baseUrl = NormalizeBaseUrl();
        if (baseUrl is null)
            return null;

        var url = string.Create(CultureInfo.InvariantCulture,
            $"{baseUrl}/routing/1/calculateRoute/{fromLatitude:F3},{fromLongitude:F3}:{toLatitude:F3},{toLongitude:F3}/json?key={Uri.EscapeDataString(options.ApiKey.Trim())}&traffic=true&travelMode=car&routeType=fastest&routeRepresentation=summaryOnly");

        var body = await FetchBytesAsync("rota", url, RouteTimeout,
            MaxRouteBytes, expectImage: false);
        if (body is null)
            return null;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("routes", out var routes)
                || routes.ValueKind != JsonValueKind.Array
                || routes.GetArrayLength() == 0
                || routes[0].ValueKind != JsonValueKind.Object
                || !routes[0].TryGetProperty("summary", out var summary)
                || summary.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning(
                    "Trânsito TomTom: resposta da rota sem routes[0].summary; " +
                    "tempo indisponível.");
                return null;
            }

            var travelSeconds = GetDouble(summary, "travelTimeInSeconds");
            var lengthMeters = GetDouble(summary, "lengthInMeters");
            if (travelSeconds is null or < 0 || lengthMeters is null or < 0)
            {
                logger.LogWarning(
                    "Trânsito TomTom: resumo da rota sem tempo/distância válidos; " +
                    "tempo indisponível.");
                return null;
            }

            var delaySeconds = GetDouble(summary, "trafficDelayInSeconds");
            return new PublicDriveTimeResponse(
                Math.Round(travelSeconds.Value / 60, 1, MidpointRounding.AwayFromZero),
                delaySeconds is >= 0
                    ? Math.Round(delaySeconds.Value / 60, 1, MidpointRounding.AwayFromZero)
                    : null,
                Math.Round(lengthMeters.Value / 1000, 2, MidpointRounding.AwayFromZero));
        }
        catch (JsonException)
        {
            logger.LogWarning(
                "Trânsito TomTom: resposta da rota não é JSON válido; " +
                "tempo indisponível.");
            return null;
        }
    }

    /// <summary>
    /// Rota completa (sem summaryOnly): resumo + geometria dos legs +
    /// passo a passo (instructionsType=text, language=pt-BR, na mesma
    /// chamada). A linha é amostrada para no máximo MaxRoutePoints
    /// pontos (início/fim sempre presentes) e coordenadas fora do
    /// globo ou geometria vazia viram falha graciosa (null).
    /// Instruções ausentes/ilegíveis NÃO derrubam a rota: Steps volta
    /// null e o front esconde a lista.
    /// </summary>
    private async Task<PublicRouteResponse?> FetchRouteAsync(
        double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude)
    {
        var baseUrl = NormalizeBaseUrl();
        if (baseUrl is null)
            return null;

        var url = string.Create(CultureInfo.InvariantCulture,
            $"{baseUrl}/routing/1/calculateRoute/{fromLatitude:F3},{fromLongitude:F3}:{toLatitude:F3},{toLongitude:F3}/json?key={Uri.EscapeDataString(options.ApiKey.Trim())}&traffic=true&travelMode=car&routeType=fastest&instructionsType=text&language=pt-BR");

        var body = await FetchBytesAsync("rota-geometria", url, RouteTimeout,
            MaxRouteGeometryBytes, expectImage: false);
        if (body is null)
            return null;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("routes", out var routes)
                || routes.ValueKind != JsonValueKind.Array
                || routes.GetArrayLength() == 0
                || routes[0].ValueKind != JsonValueKind.Object
                || !routes[0].TryGetProperty("summary", out var summary)
                || summary.ValueKind != JsonValueKind.Object
                || !routes[0].TryGetProperty("legs", out var legs)
                || legs.ValueKind != JsonValueKind.Array)
            {
                logger.LogWarning(
                    "Trânsito TomTom: resposta da rota sem summary/legs; " +
                    "rota indisponível.");
                return null;
            }

            var travelSeconds = GetDouble(summary, "travelTimeInSeconds");
            var lengthMeters = GetDouble(summary, "lengthInMeters");
            if (travelSeconds is null or < 0 || lengthMeters is null or < 0)
                return null;

            var points = new List<double[]>();
            foreach (var leg in legs.EnumerateArray())
            {
                if (leg.ValueKind != JsonValueKind.Object
                    || !leg.TryGetProperty("points", out var legPoints)
                    || legPoints.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (var point in legPoints.EnumerateArray())
                {
                    if (point.ValueKind != JsonValueKind.Object)
                        continue;
                    var latitude = GetDouble(point, "latitude");
                    var longitude = GetDouble(point, "longitude");
                    if (latitude is null or < -90 or > 90
                        || longitude is null or < -180 or > 180)
                        continue;
                    // Leg seguinte repete o último ponto do anterior.
                    if (points.Count > 0
                        && points[^1][0] == latitude.Value
                        && points[^1][1] == longitude.Value)
                        continue;
                    points.Add(new[] { latitude.Value, longitude.Value });
                }
            }
            if (points.Count < 2)
            {
                logger.LogWarning(
                    "Trânsito TomTom: rota sem geometria aproveitável; " +
                    "rota indisponível.");
                return null;
            }

            points = SamplePoints(points, MaxRoutePoints);

            var delaySeconds = GetDouble(summary, "trafficDelayInSeconds");
            return new PublicRouteResponse(
                Math.Round(travelSeconds.Value / 60, 1, MidpointRounding.AwayFromZero),
                delaySeconds is >= 0
                    ? Math.Round(delaySeconds.Value / 60, 1, MidpointRounding.AwayFromZero)
                    : null,
                Math.Round(lengthMeters.Value / 1000, 2, MidpointRounding.AwayFromZero),
                points,
                ParseSteps(routes[0]));
        }
        catch (JsonException)
        {
            logger.LogWarning(
                "Trânsito TomTom: resposta da rota não é JSON válido; " +
                "rota indisponível.");
            return null;
        }
    }

    /// <summary>
    /// Passo a passo de routes[0].guidance.instructions (pedido com
    /// instructionsType=text e language=pt-BR): texto pronto da
    /// fonte, código da manobra, rua/via, placa, saída e distâncias
    /// derivadas do routeOffsetInMeters de cada instrução (da
    /// anterior até esta e desta até a próxima). Guidance ausente,
    /// vazio ou sem instrução aproveitável = null (rota sem lista,
    /// não falha). Instrução sem message ganha texto curto em pt-BR
    /// montado do código da manobra; textos são aparados e limitados
    /// em tamanho (corpo da fonte não vira payload sem teto).
    /// </summary>
    private static IReadOnlyList<PublicRouteStepResponse>? ParseSteps(JsonElement route)
    {
        if (!route.TryGetProperty("guidance", out var guidance)
            || guidance.ValueKind != JsonValueKind.Object
            || !guidance.TryGetProperty("instructions", out var instructions)
            || instructions.ValueKind != JsonValueKind.Array
            || instructions.GetArrayLength() == 0)
            return null;

        // Primeira passada: campos crus + offset (distância da origem
        // até a manobra), para derivar as distâncias entre manobras.
        var raw = new List<(
            string? Message, string? Maneuver, string? InstructionType,
            string? Street, IReadOnlyList<string> RoadNumbers,
            string? SignpostText, string? ExitNumber,
            int? RoundaboutExitNumber, int OffsetMeters,
            int? TravelTimeSeconds, double? Latitude, double? Longitude)>();
        foreach (var instruction in instructions.EnumerateArray())
        {
            if (raw.Count >= MaxRouteSteps)
                break;
            if (instruction.ValueKind != JsonValueKind.Object)
                continue;

            var offset = GetDouble(instruction, "routeOffsetInMeters");
            double? latitude = null;
            double? longitude = null;
            if (instruction.TryGetProperty("point", out var point)
                && point.ValueKind == JsonValueKind.Object)
            {
                var pointLatitude = GetDouble(point, "latitude");
                var pointLongitude = GetDouble(point, "longitude");
                if (pointLatitude is >= -90 and <= 90
                    && pointLongitude is >= -180 and <= 180)
                {
                    latitude = pointLatitude;
                    longitude = pointLongitude;
                }
            }

            var roadNumbers = new List<string>();
            if (instruction.TryGetProperty("roadNumbers", out var numbers)
                && numbers.ValueKind == JsonValueKind.Array)
            {
                foreach (var number in numbers.EnumerateArray())
                {
                    if (number.ValueKind == JsonValueKind.String
                        && CleanText(number.GetString(), 40) is { } cleaned
                        && roadNumbers.Count < 6)
                        roadNumbers.Add(cleaned);
                }
            }

            var travelTime = GetDouble(instruction, "travelTimeInSeconds");
            var roundaboutExit = GetDouble(instruction, "roundaboutExitNumber");
            raw.Add((
                CleanText(GetString(instruction, "message"), 300),
                CleanText(GetString(instruction, "maneuver"), 60),
                CleanText(GetString(instruction, "instructionType"), 60),
                CleanText(GetString(instruction, "street"), 200),
                roadNumbers,
                CleanText(GetString(instruction, "signpostText"), 200),
                CleanText(GetString(instruction, "exitNumber"), 40),
                roundaboutExit is >= 0 and <= 99
                    ? (int)Math.Round(roundaboutExit.Value)
                    : null,
                offset is >= 0 ? (int)Math.Round(offset.Value) : 0,
                travelTime is >= 0 ? (int)Math.Round(travelTime.Value) : null,
                latitude,
                longitude));
        }
        if (raw.Count == 0)
            return null;

        var steps = new List<PublicRouteStepResponse>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            var current = raw[i];
            var fromPrevious = i == 0
                ? 0
                : Math.Max(0, current.OffsetMeters - raw[i - 1].OffsetMeters);
            int? toNext = i + 1 < raw.Count
                ? Math.Max(0, raw[i + 1].OffsetMeters - current.OffsetMeters)
                : null;
            steps.Add(new PublicRouteStepResponse(
                current.Message ?? ManeuverFallbackText(current.Maneuver, current.Street),
                current.Maneuver,
                current.InstructionType,
                current.Street,
                current.RoadNumbers,
                current.SignpostText,
                current.ExitNumber,
                current.RoundaboutExitNumber,
                current.OffsetMeters,
                fromPrevious,
                toNext,
                current.TravelTimeSeconds,
                current.Latitude,
                current.Longitude));
        }
        return steps;
    }

    /// <summary>
    /// Texto curto em pt-BR para instrução sem message da fonte,
    /// montado do código da manobra (e da rua, quando nomeada).
    /// Código desconhecido/ausente vira "Siga em frente" — a lista
    /// nunca traz passo vazio.
    /// </summary>
    private static string ManeuverFallbackText(string? maneuver, string? street)
    {
        var text = maneuver switch
        {
            "DEPART" => "Saia em direção ao destino",
            "STRAIGHT" or "FOLLOW" => "Siga em frente",
            "KEEP_RIGHT" => "Mantenha-se à direita",
            "BEAR_RIGHT" => "Pegue a bifurcação à direita",
            "TURN_RIGHT" => "Vire à direita",
            "SHARP_RIGHT" => "Vire fechado à direita",
            "KEEP_LEFT" => "Mantenha-se à esquerda",
            "BEAR_LEFT" => "Pegue a bifurcação à esquerda",
            "TURN_LEFT" => "Vire à esquerda",
            "SHARP_LEFT" => "Vire fechado à esquerda",
            "MAKE_UTURN" or "TRY_MAKE_UTURN" => "Faça o retorno",
            "ENTER_MOTORWAY" or "ENTER_FREEWAY" or "ENTER_HIGHWAY" =>
                "Entre na rodovia",
            "TAKE_EXIT" => "Pegue a saída",
            "MOTORWAY_EXIT_LEFT" => "Pegue a saída à esquerda",
            "MOTORWAY_EXIT_RIGHT" => "Pegue a saída à direita",
            "TAKE_FERRY" => "Pegue a balsa",
            "ROUNDABOUT_CROSS" => "Atravesse a rotatória",
            "ROUNDABOUT_RIGHT" => "Na rotatória, pegue a saída à direita",
            "ROUNDABOUT_LEFT" => "Na rotatória, pegue a saída à esquerda",
            "ROUNDABOUT_BACK" => "Contorne a rotatória",
            "SWITCH_PARALLEL_ROAD" => "Pegue a via lateral",
            "SWITCH_MAIN_ROAD" => "Volte para a via principal",
            "ENTRANCE_RAMP" => "Pegue a rampa de acesso",
            "ARRIVE" => "Você chegou ao destino",
            "ARRIVE_LEFT" => "Você chegou ao destino, à esquerda",
            "ARRIVE_RIGHT" => "Você chegou ao destino, à direita",
            "WAYPOINT_LEFT" or "WAYPOINT_RIGHT" or "WAYPOINT_REACHED" =>
                "Você chegou ao ponto intermediário",
            _ => "Siga em frente",
        };
        return street is null ? $"{text}." : $"{text} ({street}).";
    }

    /// <summary>
    /// Uma faixa da isócrona de carro (calculateReachableRange com
    /// orçamento de tempo): centro + contorno do polígono fechado e
    /// amostrado para no máximo MaxReachableRangePoints pontos.
    /// Contorno ausente/curto demais ou centro inválido = null
    /// (falha graciosa; quem chama pode devolver as outras faixas).
    /// </summary>
    private async Task<PublicReachableRangeResponse?> FetchReachableRangeAsync(
        double latitude, double longitude, int minutes)
    {
        var baseUrl = NormalizeBaseUrl();
        if (baseUrl is null)
            return null;

        var url = string.Create(CultureInfo.InvariantCulture,
            $"{baseUrl}/routing/1/calculateReachableRange/{latitude:F3},{longitude:F3}/json?key={Uri.EscapeDataString(options.ApiKey.Trim())}&timeBudgetInSec={minutes * 60}&traffic=true&travelMode=car&routeType=fastest&smoothing=weak");

        var body = await FetchBytesAsync("alcance", url, ReachableRangeTimeout,
            MaxReachableRangeBytes, expectImage: false);
        if (body is null)
            return null;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("reachableRange", out var range)
                || range.ValueKind != JsonValueKind.Object
                || !range.TryGetProperty("center", out var center)
                || center.ValueKind != JsonValueKind.Object
                || !range.TryGetProperty("boundary", out var boundary)
                || boundary.ValueKind != JsonValueKind.Array)
            {
                logger.LogWarning(
                    "Trânsito TomTom: resposta do alcance sem reachableRange; " +
                    "alcance indisponível.");
                return null;
            }

            var centerLatitude = GetDouble(center, "latitude");
            var centerLongitude = GetDouble(center, "longitude");
            if (centerLatitude is null or < -90 or > 90
                || centerLongitude is null or < -180 or > 180)
                return null;

            var points = new List<double[]>();
            foreach (var point in boundary.EnumerateArray())
            {
                if (point.ValueKind != JsonValueKind.Object)
                    continue;
                var pointLatitude = GetDouble(point, "latitude");
                var pointLongitude = GetDouble(point, "longitude");
                if (pointLatitude is null or < -90 or > 90
                    || pointLongitude is null or < -180 or > 180)
                    continue;
                if (points.Count > 0
                    && points[^1][0] == pointLatitude.Value
                    && points[^1][1] == pointLongitude.Value)
                    continue;
                points.Add(new[] { pointLatitude.Value, pointLongitude.Value });
            }
            // Polígono precisa de pelo menos um triângulo.
            if (points.Count < 3)
            {
                logger.LogWarning(
                    "Trânsito TomTom: alcance sem contorno aproveitável; " +
                    "alcance indisponível.");
                return null;
            }

            points = SamplePoints(points, MaxReachableRangePoints);
            // Contorno fechado para o front desenhar o polígono direto.
            if (points[0][0] != points[^1][0] || points[0][1] != points[^1][1])
                points.Add(new[] { points[0][0], points[0][1] });

            return new PublicReachableRangeResponse(
                "car",
                new[] { centerLatitude.Value, centerLongitude.Value },
                new[] { new PublicReachableRangeBandResponse(minutes, points) });
        }
        catch (JsonException)
        {
            logger.LogWarning(
                "Trânsito TomTom: resposta do alcance não é JSON válido; " +
                "alcance indisponível.");
            return null;
        }
    }

    /// <summary>
    /// Amostra a linha/contorno para no máximo maxPoints pontos,
    /// mantendo início e fim (o desenho no celular não precisa de
    /// todos os pontos da fonte).
    /// </summary>
    private static List<double[]> SamplePoints(List<double[]> points, int maxPoints)
    {
        if (points.Count <= maxPoints)
            return points;
        var step = (double)(points.Count - 1) / (maxPoints - 1);
        var sampled = new List<double[]>(maxPoints);
        for (var i = 0; i < maxPoints; i++)
            sampled.Add(points[(int)Math.Round(i * step)]);
        return sampled;
    }

    /// <summary>
    /// GET com timeout próprio e teto de corpo; null em qualquer falha —
    /// rede, timeout, HTTP de erro (inclui cota estourada e chave
    /// recusada), content-type inesperado no tile ou corpo gigante.
    /// Nunca lança e nunca loga URL/chave/coordenada/corpo.
    /// </summary>
    private async Task<byte[]?> FetchBytesAsync(string callName, string url,
        TimeSpan timeout, int maxBytes, bool expectImage)
    {
        try
        {
            using var timeoutSource = new CancellationTokenSource(timeout);
            using var response = await httpClient.GetAsync(url,
                HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Trânsito TomTom: chamada {Call} respondeu HTTP {StatusCode}; " +
                    "indisponível.", callName, (int)response.StatusCode);
                return null;
            }

            if (expectImage)
            {
                var mediaType = response.Content.Headers.ContentType?.MediaType;
                if (mediaType is null
                    || !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                {
                    logger.LogWarning(
                        "Trânsito TomTom: chamada {Call} não devolveu imagem; " +
                        "indisponível.", callName);
                    return null;
                }
            }

            await using var stream = await response.Content
                .ReadAsStreamAsync(timeoutSource.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeoutSource.Token)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                {
                    logger.LogWarning(
                        "Trânsito TomTom: resposta da chamada {Call} acima do " +
                        "tamanho esperado; indisponível.", callName);
                    return null;
                }
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }
        catch (Exception exception)
        {
            // Timeout chega como TaskCanceledException; rede/DNS como
            // HttpRequestException. Sem URL (ela leva a chave), sem
            // coordenada, sem corpo: só a chamada e o tipo do erro.
            logger.LogWarning(
                "Trânsito TomTom: falha na chamada {Call} ({ErrorType}); " +
                "indisponível.", callName, exception.GetType().Name);
            return null;
        }
    }

    private string? NormalizeBaseUrl()
    {
        var value = string.IsNullOrWhiteSpace(options.BaseUrl)
            ? TomTomOptions.DefaultBaseUrl
            : options.BaseUrl.Trim();
        value = value.TrimEnd('/');
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            return value;

        logger.LogWarning(
            "Trânsito TomTom: base URL inválida na configuração TomTom; " +
            "camada indisponível.");
        return null;
    }

    private static double? GetDouble(JsonElement summary, string property) =>
        summary.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var number)
            ? number
            : null;

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Texto da fonte aparado e com teto; vazio/espaços = null.</summary>
    private static string? CleanText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength].TrimEnd();
    }

    /// <summary>
    /// Cache em memória com TTL, teto de entradas e uma busca só por
    /// chave (Lazy compartilhado, igual ao cache do clima). Falha
    /// (null) sai do cache na hora; vencida é trocada no próximo
    /// acesso; acima do teto, vencidas e depois as que vencem antes
    /// são despejadas na inserção.
    /// </summary>
    private sealed class BoundedCache<T>(int maxEntries) where T : class
    {
        private sealed record Entry(DateTimeOffset ExpiresAtUtc,
            Lazy<Task<T?>> Fetch);

        private readonly ConcurrentDictionary<string, Entry> _entries = new();

        public async Task<T?> GetOrFetchAsync(string key, TimeSpan ttl,
            Func<Task<T?>> fetch, CancellationToken cancellationToken)
        {
            while (true)
            {
                var entry = _entries.GetOrAdd(key, _ => new Entry(
                    DateTimeOffset.UtcNow + ttl,
                    new Lazy<Task<T?>>(fetch,
                        LazyThreadSafetyMode.ExecutionAndPublication)));

                if (entry.ExpiresAtUtc <= DateTimeOffset.UtcNow)
                {
                    // Vencida: remove só se ainda for esta entrada
                    // (outra chamada pode já ter trocado) e tenta de novo.
                    _entries.TryRemove(KeyValuePair.Create(key, entry));
                    continue;
                }

                Prune();

                // WaitAsync: o cancelamento de quem pediu não cancela
                // a busca compartilhada da chave.
                var result = await entry.Fetch.Value.WaitAsync(cancellationToken);
                if (result is null)
                    _entries.TryRemove(KeyValuePair.Create(key, entry));
                return result;
            }
        }

        private void Prune()
        {
            if (_entries.Count <= maxEntries)
                return;

            var now = DateTimeOffset.UtcNow;
            foreach (var pair in _entries)
            {
                if (pair.Value.ExpiresAtUtc <= now)
                    _entries.TryRemove(pair);
            }

            // Ainda acima do teto: despeja quem vence antes (na
            // prática, as entradas mais antigas) até caber.
            while (_entries.Count > maxEntries)
            {
                var oldest = _entries
                    .OrderBy(pair => pair.Value.ExpiresAtUtc)
                    .FirstOrDefault();
                if (oldest.Key is null
                    || !_entries.TryRemove(
                        KeyValuePair.Create(oldest.Key, oldest.Value)))
                    break;
            }
        }
    }
}
