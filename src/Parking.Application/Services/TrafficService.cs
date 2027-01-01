using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;

namespace Parking.Application.Services;

/// <summary>
/// Trânsito público da Maré (sem login): config da camada, tiles de
/// fluxo/incidentes e tempo de carro, tudo via proxy da TomTom com a
/// chave só no servidor (ver <see cref="ITrafficProvider"/>).
///
/// Regras fechadas da etapa:
/// - Sem chave no servidor: config responde enabled=false; tile e
///   tempo respondem 503 em português. A API sobe normal e o front
///   esconde a camada — trânsito é enfeite útil, nunca dependência.
/// - Validação antes de gastar cota: camada só flow|incidents, zoom
///   0–22 e x/y dentro da grade do zoom (0..2^zoom−1); coordenadas
///   dentro do globo e distância em linha reta de no máximo 600 km
///   (tempo de carro é para decidir ir ao local, não para cruzar o
///   país queimando cota). Fora disso, 400 em português.
/// - Origem/destino arredondados a 3 casas (~110 m) antes de sair do
///   servidor: a TomTom nunca recebe a coordenada exata da pessoa e
///   pedidos vizinhos compartilham o cache de ~5 min. Origem colada
///   no destino (menos de 50 m) responde zero sem chamar a fonte.
/// - Falha da fonte: tile vira 502, tempo vira 503 — sempre mensagem
///   genérica em português, sem chave, sem URL, sem corpo da TomTom.
/// - Rota traz o passo a passo em pt-BR (instructionsType=text,
///   language=pt-BR na mesma chamada da geometria, sem custo extra de
///   cota); fonte sem instruções = steps null, rota continua válida.
/// - Raio de alcance (isócrona) é só de carro, faixas fixas de
///   5/10/15 min: a TomTom proíbe pedestrian/bicycle no
///   calculateReachableRange, então mode=pedestrian é 400 honesto em
///   vez de polígono inventado (a pé, círculo estimado é do front,
///   rotulado como estimativa).
/// </summary>
public class TrafficService(ITrafficProvider trafficProvider)
{
    /// <summary>Distância máxima em linha reta aceita no tempo de carro.</summary>
    public const double MaxDriveDistanceKm = 600;

    private const string DisabledMessage =
        "Trânsito indisponível no momento.";

    /// <summary>Config pública da camada: só enabled, nunca a chave.</summary>
    public PublicTrafficConfigResponse GetConfig() =>
        new(trafficProvider.Enabled);

    /// <summary>Tile PNG da camada; 400 fora da grade, 503 sem chave, 502 com a fonte fora.</summary>
    public async Task<byte[]> GetTileAsync(string layer, int zoom, int x, int y,
        CancellationToken cancellationToken = default)
    {
        var normalizedLayer = layer.Trim().ToLowerInvariant();
        if (normalizedLayer is not ("flow" or "incidents"))
            throw new ValidationException(
                "Camada de trânsito inválida. Use flow ou incidents.");
        if (zoom is < 0 or > 22)
            throw new ValidationException(
                "Zoom do mapa inválido. Use um valor entre 0 e 22.");
        var maxTile = (1 << zoom) - 1;
        if (x < 0 || x > maxTile || y < 0 || y > maxTile)
            throw new ValidationException(
                "Tile fora da grade do mapa para esse zoom.");

        if (!trafficProvider.Enabled)
            throw new ServiceUnavailableException(DisabledMessage);

        return await trafficProvider.GetTileAsync(normalizedLayer, zoom, x, y,
                cancellationToken)
            ?? throw new BadGatewayException(
                "Não foi possível carregar o trânsito agora.");
    }

    /// <summary>Tempo de carro com trânsito; 400 coordenada/distância inválida, 503 sem chave ou fonte fora.</summary>
    public async Task<PublicDriveTimeResponse> GetDriveTimeAsync(
        double? fromLatitude, double? fromLongitude,
        double? toLatitude, double? toLongitude,
        CancellationToken cancellationToken = default)
    {
        if (fromLatitude is null || fromLongitude is null
            || toLatitude is null || toLongitude is null)
            throw new ValidationException(
                "Informe origem e destino: fromLat, fromLng, toLat e toLng.");
        ValidateCoordinate(fromLatitude.Value, -90, 90, "fromLat");
        ValidateCoordinate(fromLongitude.Value, -180, 180, "fromLng");
        ValidateCoordinate(toLatitude.Value, -90, 90, "toLat");
        ValidateCoordinate(toLongitude.Value, -180, 180, "toLng");

        var straightLineKm = HaversineKm(fromLatitude.Value, fromLongitude.Value,
            toLatitude.Value, toLongitude.Value);
        if (straightLineKm > MaxDriveDistanceKm)
            throw new ValidationException(
                $"Origem e destino estão longe demais para estimar o tempo de carro " +
                $"(máximo de {MaxDriveDistanceKm:0} km em linha reta).");

        if (!trafficProvider.Enabled)
            throw new ServiceUnavailableException(DisabledMessage);

        // Colado no destino: zero honesto, sem gastar chamada da cota.
        if (straightLineKm < 0.05)
            return new PublicDriveTimeResponse(0, 0, 0);

        return await trafficProvider.GetDriveTimeAsync(
                RoundToGrid(fromLatitude.Value), RoundToGrid(fromLongitude.Value),
                RoundToGrid(toLatitude.Value), RoundToGrid(toLongitude.Value),
                cancellationToken)
            ?? throw new ServiceUnavailableException(
                "Tempo de carro indisponível no momento.");
    }

    /// <summary>Rota de carro com trânsito (resumo + linha); mesmas regras do tempo de carro.</summary>
    public async Task<PublicRouteResponse> GetRouteAsync(
        double? fromLatitude, double? fromLongitude,
        double? toLatitude, double? toLongitude,
        CancellationToken cancellationToken = default)
    {
        if (fromLatitude is null || fromLongitude is null
            || toLatitude is null || toLongitude is null)
            throw new ValidationException(
                "Informe origem e destino: fromLat, fromLng, toLat e toLng.");
        ValidateCoordinate(fromLatitude.Value, -90, 90, "fromLat");
        ValidateCoordinate(fromLongitude.Value, -180, 180, "fromLng");
        ValidateCoordinate(toLatitude.Value, -90, 90, "toLat");
        ValidateCoordinate(toLongitude.Value, -180, 180, "toLng");

        var straightLineKm = HaversineKm(fromLatitude.Value, fromLongitude.Value,
            toLatitude.Value, toLongitude.Value);
        if (straightLineKm > MaxDriveDistanceKm)
            throw new ValidationException(
                $"Origem e destino estão longe demais para traçar a rota " +
                $"(máximo de {MaxDriveDistanceKm:0} km em linha reta).");

        if (!trafficProvider.Enabled)
            throw new ServiceUnavailableException(DisabledMessage);

        // Colado no destino: linha de dois pontos e passo único de
        // chegada, sem gastar cota.
        if (straightLineKm < 0.05)
            return new PublicRouteResponse(0, 0, 0,
                new[]
                {
                    new[] { fromLatitude.Value, fromLongitude.Value },
                    new[] { toLatitude.Value, toLongitude.Value },
                },
                new[]
                {
                    new PublicRouteStepResponse(
                        "Você chegou ao destino.", "ARRIVE",
                        "LOCATION_ARRIVAL", null, [], null, null, null,
                        0, 0, null, 0,
                        toLatitude.Value, toLongitude.Value),
                });

        return await trafficProvider.GetRouteAsync(
                RoundToGrid(fromLatitude.Value), RoundToGrid(fromLongitude.Value),
                RoundToGrid(toLatitude.Value), RoundToGrid(toLongitude.Value),
                cancellationToken)
            ?? throw new ServiceUnavailableException(
                "Rota indisponível no momento.");
    }

    /// <summary>Faixas aceitas do raio de alcance, em minutos de carro.</summary>
    public static readonly int[] ReachableRangeMinutes = [5, 10, 15];

    /// <summary>
    /// Raio de alcance de carro (isócrona) a partir de lat/lng, nas
    /// faixas pedidas em <paramref name="minutes"/> (lista separada
    /// por vírgula só com 5, 10 e/ou 15; omitido/vazio = as três).
    /// <paramref name="mode"/> omitido/vazio ou "car" = carro;
    /// "pedestrian" é 400 explicando o limite da fonte (a TomTom
    /// proíbe pedestrian/bicycle no calculateReachableRange — raio a
    /// pé não é inventado aqui); outro valor é 400. Origem
    /// arredondada a 3 casas e cache de ~5 min por grade+faixa no
    /// provider. As faixas são buscadas em paralelo e a resposta pode
    /// vir parcial (faixa que falhou fica fora); todas falhando ou
    /// sem chave = 503 gracioso.
    /// </summary>
    public async Task<PublicReachableRangeResponse> GetReachableRangeAsync(
        double? latitude, double? longitude, string? minutes, string? mode,
        CancellationToken cancellationToken = default)
    {
        var normalizedMode = string.IsNullOrWhiteSpace(mode)
            ? "car"
            : mode.Trim().ToLowerInvariant();
        if (normalizedMode == "pedestrian")
            throw new ValidationException(
                "Raio de alcance a pé não é suportado pela fonte de rotas " +
                "(a TomTom não calcula isócrona para pedestre). " +
                "Use mode=car ou desenhe um círculo estimado rotulado como estimativa.");
        if (normalizedMode != "car")
            throw new ValidationException(
                "Modo inválido (mode). Use \"car\" (carro).");

        if (latitude is null || longitude is null)
            throw new ValidationException(
                "Informe a origem: lat e lng.");
        ValidateCoordinate(latitude.Value, -90, 90, "lat");
        ValidateCoordinate(longitude.Value, -180, 180, "lng");

        var bands = ParseReachableRangeMinutes(minutes);

        if (!trafficProvider.Enabled)
            throw new ServiceUnavailableException(DisabledMessage);

        var gridLatitude = RoundToGrid(latitude.Value);
        var gridLongitude = RoundToGrid(longitude.Value);
        var results = await Task.WhenAll(bands.Select(band =>
            trafficProvider.GetReachableRangeAsync(
                gridLatitude, gridLongitude, band, cancellationToken)));

        var ranges = results
            .Where(result => result is not null)
            .SelectMany(result => result!.Ranges)
            .OrderBy(range => range.Minutes)
            .ToList();
        if (ranges.Count == 0)
            throw new ServiceUnavailableException(
                "Raio de alcance indisponível no momento.");

        // Centro da primeira faixa que deu certo (todas partem da
        // mesma origem encaixada na via).
        var center = results.First(result => result is not null)!.Center;
        return new PublicReachableRangeResponse("car", center, ranges);
    }

    private static List<int> ParseReachableRangeMinutes(string? minutes)
    {
        if (string.IsNullOrWhiteSpace(minutes))
            return [.. ReachableRangeMinutes];

        var bands = new List<int>();
        foreach (var item in minutes.Split(','))
        {
            if (!int.TryParse(item.Trim(), out var band)
                || !ReachableRangeMinutes.Contains(band))
                throw new ValidationException(
                    "Faixa inválida (minutes). Use 5, 10 e/ou 15 minutos, " +
                    "separados por vírgula (ex.: minutes=5,10,15).");
            if (!bands.Contains(band))
                bands.Add(band);
        }
        bands.Sort();
        return bands;
    }

    private static void ValidateCoordinate(double value, double min, double max,
        string parameter)
    {
        if (!double.IsFinite(value) || value < min || value > max)
            throw new ValidationException(
                $"Coordenada inválida em {parameter}. " +
                $"Use um número entre {min:0} e {max:0}.");
    }

    private static double RoundToGrid(double coordinate)
    {
        var rounded = Math.Round(coordinate, 3, MidpointRounding.AwayFromZero);
        return rounded == 0 ? 0 : rounded; // evita "-0.000" na grade/URL
    }

    private static double HaversineKm(double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude)
    {
        const double earthRadiusKm = 6371;
        var deltaLatitude = DegreesToRadians(toLatitude - fromLatitude);
        var deltaLongitude = DegreesToRadians(toLongitude - fromLongitude);
        var a = Math.Sin(deltaLatitude / 2) * Math.Sin(deltaLatitude / 2)
            + Math.Cos(DegreesToRadians(fromLatitude))
            * Math.Cos(DegreesToRadians(toLatitude))
            * Math.Sin(deltaLongitude / 2) * Math.Sin(deltaLongitude / 2);
        return 2 * earthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    private static double DegreesToRadians(double degrees) =>
        degrees * Math.PI / 180;
}
