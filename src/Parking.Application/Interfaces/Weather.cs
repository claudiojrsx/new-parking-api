using Parking.Application.Dtos;

namespace Parking.Application.Interfaces;

/// <summary>
/// Clima e condição do mar por coordenada (Open-Meteo Forecast +
/// Marine, sem chave). A implementação (Infrastructure) chama as duas
/// fontes em paralelo com timeout curto, cacheia em memória por grade
/// de coordenadas arredondadas a 2 casas decimais (~1,1 km) por ~30 min
/// e devolve o que conseguiu: uma fonte fora do ar vira a seção dela
/// null, sem derrubar a outra. Devolve null só quando nenhuma das duas
/// trouxe dado (quem chama traduz para 503) — falha total não é
/// cacheada, então a próxima chamada tenta de novo.
///
/// A coordenada pedida é arredondada para a grade antes de sair daqui:
/// a fonte externa nunca recebe a coordenada exata do quiosque, e
/// quiosques vizinhos compartilham a mesma resposta/cache.
/// </summary>
public interface IPlaceWeatherProvider
{
    /// <summary>
    /// Condições atuais na grade da coordenada; null se as duas fontes
    /// falharem ou não trouxerem nenhum campo.
    /// </summary>
    Task<PublicWeatherResponse?> GetCurrentAsync(double latitude, double longitude,
        bool includeMarine, CancellationToken cancellationToken = default);
}

/// <summary>
/// Seção "Weather" do appsettings. As URLs base têm padrão público da
/// Open-Meteo e só existem configuráveis para teste (stub local) ou
/// troca futura de fonte — nenhuma variável nova é obrigatória em
/// produção e não há segredo aqui (a fonte é sem chave). Valor vazio
/// volta ao padrão; valor inválido derruba só esta funcionalidade
/// (503), nunca a API inteira.
/// </summary>
public class WeatherOptions
{
    public const string SectionName = "Weather";

    public const string DefaultForecastBaseUrl = "https://api.open-meteo.com";
    public const string DefaultMarineBaseUrl = "https://marine-api.open-meteo.com";

    /// <summary>Base da API de previsão (sem barra no final; o caminho /v1/forecast é acrescentado).</summary>
    public string ForecastBaseUrl { get; set; } = DefaultForecastBaseUrl;

    /// <summary>Base da API marinha (sem barra no final; o caminho /v1/marine é acrescentado).</summary>
    public string MarineBaseUrl { get; set; } = DefaultMarineBaseUrl;
}
