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

    // Tetos de memória: tile PNG 256×256 real tem poucos KB (transparente
    // na maior parte); 2.000 tiles cobrem várias cidades/zooms por 2 min
    // sem crescer sem limite sob varredura de tiles.
    private const int MaxTileCacheEntries = 2000;
    private const int MaxDriveTimeCacheEntries = 1000;
    private const int MaxRouteCacheEntries = 500;
    // Teto de pontos da linha devolvida ao front (amostragem mantém
    // início/fim): rota longa da TomTom traz milhares de pontos e o
    // desenho no celular não precisa de todos.
    private const int MaxTileBytes = 512 * 1024;
    private const int MaxRouteBytes = 256 * 1024;
    private const int MaxRouteGeometryBytes = 2 * 1024 * 1024;
    private const int MaxRoutePoints = 1500;

    private static readonly BoundedCache<byte[]> TileCache = new(MaxTileCacheEntries);
    private static readonly BoundedCache<PublicDriveTimeResponse> DriveTimeCache =
        new(MaxDriveTimeCacheEntries);
    private static readonly BoundedCache<PublicRouteResponse> RouteCache =
        new(MaxRouteCacheEntries);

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
    /// Rota completa (sem summaryOnly): resumo + geometria dos legs.
    /// A linha é amostrada para no máximo MaxRoutePoints pontos
    /// (início/fim sempre presentes) e coordenadas fora do globo ou
    /// geometria vazia viram falha graciosa (null).
    /// </summary>
    private async Task<PublicRouteResponse?> FetchRouteAsync(
        double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude)
    {
        var baseUrl = NormalizeBaseUrl();
        if (baseUrl is null)
            return null;

        var url = string.Create(CultureInfo.InvariantCulture,
            $"{baseUrl}/routing/1/calculateRoute/{fromLatitude:F3},{fromLongitude:F3}:{toLatitude:F3},{toLongitude:F3}/json?key={Uri.EscapeDataString(options.ApiKey.Trim())}&traffic=true&travelMode=car&routeType=fastest");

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

            if (points.Count > MaxRoutePoints)
            {
                var step = (double)(points.Count - 1) / (MaxRoutePoints - 1);
                var sampled = new List<double[]>(MaxRoutePoints);
                for (var i = 0; i < MaxRoutePoints; i++)
                    sampled.Add(points[(int)Math.Round(i * step)]);
                points = sampled;
            }

            var delaySeconds = GetDouble(summary, "trafficDelayInSeconds");
            return new PublicRouteResponse(
                Math.Round(travelSeconds.Value / 60, 1, MidpointRounding.AwayFromZero),
                delaySeconds is >= 0
                    ? Math.Round(delaySeconds.Value / 60, 1, MidpointRounding.AwayFromZero)
                    : null,
                Math.Round(lengthMeters.Value / 1000, 2, MidpointRounding.AwayFromZero),
                points);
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
