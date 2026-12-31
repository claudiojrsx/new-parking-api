using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Weather;

/// <summary>
/// Clima e condição do mar via Open-Meteo (sem chave, dados CC BY 4.0 —
/// a atribuição "Dados: Open-Meteo" vai na UI):
/// - Forecast: {ForecastBaseUrl}/v1/forecast, variáveis current de
///   temperatura, sensação, umidade, código WMO, dia/noite e vento.
/// - Marine: {MarineBaseUrl}/v1/marine, variáveis current de onda e
///   temperatura da superfície do mar.
///
/// Decisões fechadas da etapa:
/// - As duas chamadas vão em paralelo, timeout curto (5 s, no registro
///   do HttpClient tipado) e User-Agent identificando a Maré. Uma fonte
///   fora do ar (erro de rede, timeout, HTTP de erro, JSON inválido)
///   vira a seção dela null; as duas sem dado = null aqui, 503 na rota.
/// - Cache em memória por grade de coordenadas arredondadas a 2 casas
///   decimais (~1,1 km), TTL de 30 min: a fonte nunca recebe a
///   coordenada exata do quiosque, quiosques vizinhos compartilham a
///   resposta e o limite da fonte gratuita fica longe. Só sucesso
///   (pelo menos uma seção com dado) é cacheado — falha total sai do
///   cache na hora e a próxima chamada tenta de novo. O cache é
///   estático porque o cliente tipado é transitório (handler rotaciona
///   pelo IHttpClientFactory); as entradas são limitadas às grades dos
///   quiosques aprovados, então não há poda: entrada vencida é trocada
///   no próximo acesso à mesma grade.
/// - Concorrência: um Lazy por grade — N pedidos simultâneos na mesma
///   grade disparam uma única rodada de chamadas (sem stampede). A
///   busca compartilhada não usa o token de quem pediu: cancelar um
///   pedido não derruba a busca dos outros nem envenena o cache (ela
///   termina em no máximo o timeout e o resultado fica cacheado).
/// - Maré não entra: a Marine só oferece sea_level_height_msl
///   modelado, com precisão costeira limitada. UV também não: não é
///   variável current confiável na Forecast.
/// - Log sem coordenada, sem URL e sem corpo de resposta: só a fonte
///   que falhou e o tipo do erro/status. (O log padrão do
///   IHttpClientFactory é desligado no registro pelo mesmo motivo —
///   ele logaria a URL com as coordenadas.)
/// </summary>
public class OpenMeteoWeatherProvider(HttpClient httpClient, WeatherOptions options,
    ILogger<OpenMeteoWeatherProvider> logger) : IPlaceWeatherProvider
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    // Teto do corpo lido de cada fonte: a resposta current real tem
    // poucas centenas de bytes; o teto só protege contra base URL mal
    // configurada apontando para algo gigante.
    private const int MaxResponseBytes = 256 * 1024;

    private sealed record CacheEntry(DateTimeOffset ExpiresAtUtc,
        Lazy<Task<PublicWeatherResponse?>> Fetch);

    private static readonly ConcurrentDictionary<string, CacheEntry> Cache = new();

    public async Task<PublicWeatherResponse?> GetCurrentAsync(double latitude,
        double longitude, bool includeMarine, CancellationToken cancellationToken = default)
    {
        var gridLatitude = RoundToGrid(latitude);
        var gridLongitude = RoundToGrid(longitude);
        var key = string.Create(CultureInfo.InvariantCulture,
            $"{gridLatitude:F2},{gridLongitude:F2}") + (includeMarine ? ",marine" : "");

        while (true)
        {
            var entry = Cache.GetOrAdd(key, _ => new CacheEntry(
                DateTimeOffset.UtcNow + CacheTtl,
                new Lazy<Task<PublicWeatherResponse?>>(
                    () => FetchAsync(gridLatitude, gridLongitude, includeMarine),
                    LazyThreadSafetyMode.ExecutionAndPublication)));

            if (entry.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            {
                // Vencida: remove só se ainda for esta entrada (outra
                // chamada pode já ter trocado) e tenta de novo.
                Cache.TryRemove(KeyValuePair.Create(key, entry));
                continue;
            }

            // WaitAsync: o cancelamento de quem pediu não cancela a
            // busca compartilhada da grade.
            var result = await entry.Fetch.Value.WaitAsync(cancellationToken);
            if (result is null)
            {
                // Falha total não fica cacheada.
                Cache.TryRemove(KeyValuePair.Create(key, entry));
            }
            return result;
        }
    }

    private async Task<PublicWeatherResponse?> FetchAsync(double gridLatitude,
        double gridLongitude, bool includeMarine)
    {
        var forecastTask = FetchForecastAsync(gridLatitude, gridLongitude);
        var marineTask = includeMarine
            ? FetchMarineAsync(gridLatitude, gridLongitude)
            : Task.FromResult<(MarineConditionsResponse?, DateTime?)>((null, null));
        await Task.WhenAll(forecastTask, marineTask);

        var (weather, weatherObservedAtUtc, dailyForecast) = forecastTask.Result;
        var (marine, marineObservedAtUtc) = marineTask.Result;
        if (weather is null && marine is null && dailyForecast.Count == 0)
            return null;

        return new PublicWeatherResponse(
            weatherObservedAtUtc ?? marineObservedAtUtc ?? DateTime.UtcNow,
            weather, marine, "Open-Meteo", dailyForecast);
    }

    private async Task<(WeatherConditionsResponse? Section, DateTime? ObservedAtUtc,
        IReadOnlyList<DailyWeatherForecastResponse> DailyForecast)>
        FetchForecastAsync(double gridLatitude, double gridLongitude)
    {
        // current + daily (hoje + 2 dias) na MESMA chamada; fuso local
        // para o "hoje" da previsão bater com o dia em Brasília.
        var root = await FetchJsonAsync("Forecast", options.ForecastBaseUrl,
            WeatherOptions.DefaultForecastBaseUrl, "/v1/forecast",
            "current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code," +
            "is_day,wind_speed_10m,wind_direction_10m,wind_gusts_10m" +
            "&daily=weather_code,temperature_2m_max,temperature_2m_min," +
            "precipitation_probability_max,wind_speed_10m_max" +
            "&forecast_days=3&timezone=America%2FSao_Paulo",
            gridLatitude, gridLongitude);
        if (root is null
            || !root.Value.TryGetProperty("current", out var current)
            || current.ValueKind != JsonValueKind.Object)
            return (null, null, []);
        var dailyForecast = ParseDailyForecast(root.Value);

        var section = new WeatherConditionsResponse(
            GetDouble(current, "temperature_2m"),
            GetDouble(current, "apparent_temperature"),
            GetInt(current, "relative_humidity_2m"),
            GetInt(current, "weather_code"),
            GetIsDay(current),
            GetDouble(current, "wind_speed_10m"),
            GetInt(current, "wind_direction_10m"),
            GetDouble(current, "wind_gusts_10m"));

        // 200 sem nenhum campo não é dado: seção null (como a Marine
        // longe do mar), sem tratar como erro da outra fonte.
        var hasData = section.TemperatureC is not null
            || section.ApparentTemperatureC is not null
            || section.RelativeHumidityPercent is not null
            || section.WeatherCode is not null
            || section.IsDay is not null
            || section.WindSpeedKmh is not null
            || section.WindDirectionDegrees is not null
            || section.WindGustsKmh is not null;
        return hasData
            ? (section, GetObservedAtUtc(current, localTime: true), dailyForecast)
            : (null, null, dailyForecast);
    }

    private static IReadOnlyList<DailyWeatherForecastResponse> ParseDailyForecast(
        JsonElement root)
    {
        if (!root.TryGetProperty("daily", out var daily)
            || daily.ValueKind != JsonValueKind.Object
            || !daily.TryGetProperty("time", out var times)
            || times.ValueKind != JsonValueKind.Array)
            return [];

        var days = new List<DailyWeatherForecastResponse>();
        for (var i = 0; i < times.GetArrayLength() && days.Count < 3; i++)
        {
            if (times[i].ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(times[i].GetString()))
                continue;
            var day = new DailyWeatherForecastResponse(
                times[i].GetString()!,
                GetDailyInt(daily, "weather_code", i),
                GetDailyDouble(daily, "temperature_2m_min", i),
                GetDailyDouble(daily, "temperature_2m_max", i),
                GetDailyInt(daily, "precipitation_probability_max", i),
                GetDailyDouble(daily, "wind_speed_10m_max", i));
            if (day.WeatherCode is not null || day.TemperatureMinC is not null
                || day.TemperatureMaxC is not null)
                days.Add(day);
        }
        return days;
    }

    private static double? GetDailyDouble(JsonElement daily, string property, int index) =>
        daily.TryGetProperty(property, out var values)
        && values.ValueKind == JsonValueKind.Array
        && index < values.GetArrayLength()
        && values[index].ValueKind == JsonValueKind.Number
        && values[index].TryGetDouble(out var number)
            ? number
            : null;

    private static int? GetDailyInt(JsonElement daily, string property, int index) =>
        GetDailyDouble(daily, property, index) is { } number
            ? (int)Math.Round(number, MidpointRounding.AwayFromZero)
            : null;

    private async Task<(MarineConditionsResponse? Section, DateTime? ObservedAtUtc)>
        FetchMarineAsync(double gridLatitude, double gridLongitude)
    {
        var root = await FetchJsonAsync("Marine", options.MarineBaseUrl,
            WeatherOptions.DefaultMarineBaseUrl, "/v1/marine",
            "current=wave_height,wave_period,wave_direction,sea_surface_temperature" +
            "&timezone=UTC",
            gridLatitude, gridLongitude);
        if (root is null
            || !root.Value.TryGetProperty("current", out var current)
            || current.ValueKind != JsonValueKind.Object)
            return (null, null);

        var section = new MarineConditionsResponse(
            GetDouble(current, "wave_height"),
            GetDouble(current, "wave_period"),
            GetInt(current, "wave_direction"),
            GetDouble(current, "sea_surface_temperature"));

        // Coordenada em terra/sem célula oceânica: a fonte devolve os
        // campos null e a seção inteira vem null, sem erro.
        var hasData = section.WaveHeightMeters is not null
            || section.WavePeriodSeconds is not null
            || section.WaveDirectionDegrees is not null
            || section.SeaSurfaceTemperatureC is not null;
        return hasData
            ? (section, GetObservedAtUtc(current, localTime: false))
            : (null, null);
    }

    /// <summary>
    /// Chama uma das fontes e devolve o objeto "current" clonado (o
    /// JsonDocument é descartado aqui); null em qualquer falha — rede,
    /// timeout, HTTP de erro, base URL inválida ou JSON fora do formato
    /// documentado. Nunca lança: falha de uma fonte não derruba a outra.
    /// </summary>
    private async Task<JsonElement?> FetchJsonAsync(string sourceName,
        string? configuredBaseUrl, string defaultBaseUrl, string path,
        string query, double gridLatitude, double gridLongitude)
    {
        var baseUrl = NormalizeBaseUrl(configuredBaseUrl, defaultBaseUrl);
        if (baseUrl is null)
        {
            logger.LogWarning(
                "Clima/mar: base URL da fonte {Source} inválida na configuração Weather; " +
                "seção indisponível.", sourceName);
            return null;
        }

        var url = string.Create(CultureInfo.InvariantCulture,
            $"{baseUrl}{path}?latitude={gridLatitude:F2}&longitude={gridLongitude:F2}" +
            $"&{query}");

        try
        {
            using var response = await httpClient.GetAsync(url,
                HttpCompletionOption.ResponseHeadersRead, CancellationToken.None);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Clima/mar: fonte {Source} respondeu HTTP {StatusCode}; " +
                    "seção indisponível.", sourceName, (int)response.StatusCode);
                return null;
            }

            var body = await ReadLimitedAsync(response);
            if (body is null)
            {
                logger.LogWarning(
                    "Clima/mar: resposta da fonte {Source} acima do tamanho esperado; " +
                    "seção indisponível.", sourceName);
                return null;
            }

            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning(
                    "Clima/mar: resposta da fonte {Source} fora do formato; " +
                    "seção indisponível.", sourceName);
                return null;
            }

            return document.RootElement.Clone();
        }
        catch (Exception exception)
        {
            // Timeout do HttpClient chega como TaskCanceledException;
            // rede/DNS como HttpRequestException. Sem coordenada, sem
            // URL, sem corpo: só fonte e tipo do erro.
            logger.LogWarning(
                "Clima/mar: falha ao consultar a fonte {Source} ({ErrorType}); " +
                "seção indisponível.", sourceName, exception.GetType().Name);
            return null;
        }
    }

    private static async Task<string?> ReadLimitedAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
                return null;
            buffer.Write(chunk, 0, read);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static string? NormalizeBaseUrl(string? configured, string fallback)
    {
        var value = string.IsNullOrWhiteSpace(configured) ? fallback : configured.Trim();
        value = value.TrimEnd('/');
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? value
            : null;
    }

    private static double RoundToGrid(double coordinate)
    {
        var rounded = Math.Round(coordinate, 2, MidpointRounding.AwayFromZero);
        return rounded == 0 ? 0 : rounded; // evita "-0.00" na grade/URL
    }

    private static double? GetDouble(JsonElement current, string property) =>
        current.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var number)
            ? number
            : null;

    // A fonte manda inteiros nesses campos, mas ler como double e
    // arredondar tolera um "71.0" sem derrubar a seção.
    private static int? GetInt(JsonElement current, string property) =>
        GetDouble(current, property) is { } number
            ? (int)Math.Round(number, MidpointRounding.AwayFromZero)
            : null;

    private static bool? GetIsDay(JsonElement current)
    {
        if (!current.TryGetProperty("is_day", out var value))
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDouble(out var number) => number != 0,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    // current.time sem offset e sem segundos ("2026-12-28T14:30"):
    // Marine em UTC; Forecast em America/Sao_Paulo (fuso da previsão
    // diária), convertido para UTC aqui.
    private static DateTime? GetObservedAtUtc(JsonElement current, bool localTime)
    {
        if (!current.TryGetProperty("time", out var value)
            || value.ValueKind != JsonValueKind.String
            || !DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed))
            return null;
        if (!localTime)
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        return TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified), zone);
    }
}
