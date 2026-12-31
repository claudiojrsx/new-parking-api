namespace Parking.Application.Dtos;

/// <summary>
/// Clima e condição do mar de um quiosque de praia
/// (GET /public/parking-lots/{id}/weather, sem login). Fonte: Open-Meteo
/// (Forecast + Marine, sem chave; dados CC BY 4.0 — a UI exibe a
/// atribuição "Dados: Open-Meteo"). <paramref name="Weather"/> ou
/// <paramref name="Marine"/> vem null quando aquela fonte falhou ou não
/// trouxe nenhum campo (ex.: coordenada longe do mar); campos
/// individuais também podem ser null. As duas fontes sem dado = 503,
/// nunca um 200 vazio. <paramref name="ObservedAtUtc"/> é o instante da
/// observação da fonte (UTC), não o da resposta — com cache de ~30 min,
/// ele pode estar até ~30 min atrás do relógio.
/// </summary>
public record PublicWeatherResponse(
    DateTime ObservedAtUtc,
    WeatherConditionsResponse? Weather,
    MarineConditionsResponse? Marine,
    string Source,
    IReadOnlyList<DailyWeatherForecastResponse> DailyForecast);

/// <summary>
/// Previsão de um dia (Open-Meteo Forecast, variáveis daily, fuso
/// America/Sao_Paulo): hoje + próximos 2 dias no detalhe de qualquer
/// tipo de local. <paramref name="Date"/> é a data local (yyyy-MM-dd);
/// campos individuais podem ser null se a fonte não os trouxer.
/// </summary>
public record DailyWeatherForecastResponse(
    string Date,
    int? WeatherCode,
    double? TemperatureMinC,
    double? TemperatureMaxC,
    int? PrecipitationProbabilityPercent,
    double? WindSpeedMaxKmh);

/// <summary>
/// Condições atuais do tempo (Open-Meteo Forecast, variáveis current).
/// <paramref name="WeatherCode"/> é o código WMO da fonte (0 = céu
/// limpo, 1–3 = nublado, 45/48 = nevoeiro, 51–57 = garoa, 61–67 = chuva,
/// 80–82 = pancadas, 95–99 = trovoada — a tradução para texto/ícone é
/// do front). Direções em graus (0 = norte, sentido de onde vem o
/// vento). UV fica fora de propósito: não é variável current confiável
/// na fonte. Qualquer campo pode ser null se a fonte não o trouxer.
/// </summary>
public record WeatherConditionsResponse(
    double? TemperatureC,
    double? ApparentTemperatureC,
    int? RelativeHumidityPercent,
    int? WeatherCode,
    bool? IsDay,
    double? WindSpeedKmh,
    int? WindDirectionDegrees,
    double? WindGustsKmh);

/// <summary>
/// Condições atuais do mar (Open-Meteo Marine, variáveis current):
/// altura/período/direção da onda e temperatura da superfície do mar.
/// A coordenada do quiosque pode cair em terra — a fonte usa a célula
/// oceânica mais próxima; sem célula (ou sem dado), a seção inteira
/// vem null na resposta, sem erro. Maré fica fora de propósito: a
/// Marine só oferece <c>sea_level_height_msl</c> modelado, com precisão
/// costeira limitada — número de maré errado é pior que nenhum.
/// Qualquer campo pode ser null se a fonte não o trouxer.
/// </summary>
public record MarineConditionsResponse(
    double? WaveHeightMeters,
    double? WavePeriodSeconds,
    int? WaveDirectionDegrees,
    double? SeaSurfaceTemperatureC);
