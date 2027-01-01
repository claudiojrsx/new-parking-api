using Parking.Application.Dtos;

namespace Parking.Application.Interfaces;

/// <summary>
/// Camada de trânsito da TomTom: tiles raster de fluxo/incidentes e
/// tempo de carro com trânsito. A chave fica SÓ no servidor
/// (configuração TomTom:ApiKey / variável TomTom__ApiKey) — nunca vai
/// para o front, para o repositório nem para log; o navegador pede os
/// tiles e o tempo à própria API, que faz proxy.
///
/// Sem chave, <see cref="Enabled"/> é false e a API sobe normal: o
/// config público responde enabled=false e tiles/tempo respondem 503
/// em português (o front esconde a camada). Com chave, falha da fonte
/// (rede, timeout, HTTP de erro, cota estourada, corpo inválido) vira
/// null aqui — quem chama traduz para 502 (tile) ou 503 (tempo), sem
/// vazar chave, URL nem corpo da resposta da TomTom.
/// </summary>
public interface ITrafficProvider
{
    /// <summary>True quando há chave TomTom configurada no servidor.</summary>
    bool Enabled { get; }

    /// <summary>
    /// Tile PNG 256×256 da camada ("flow" = fluxo relativo ao fluxo
    /// livre, estilo relative0; "incidents" = incidentes, estilo s3)
    /// no zoom/x/y pedidos — já validados por quem chama. Cache em
    /// memória de ~2 min com teto de entradas. Null em qualquer falha
    /// da fonte (falha não é cacheada).
    /// </summary>
    Task<byte[]?> GetTileAsync(string layer, int zoom, int x, int y,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tempo de carro com trânsito entre origem e destino (coordenadas
    /// já validadas e arredondadas à grade de 3 casas por quem chama).
    /// Cache em memória de ~5 min por grade. Null em qualquer falha da
    /// fonte (falha não é cacheada).
    /// </summary>
    Task<PublicDriveTimeResponse?> GetDriveTimeAsync(
        double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Rota de carro com trânsito (resumo + geometria + passo a passo
    /// em pt-BR) entre origem e destino já validados/arredondados por
    /// quem chama. Cache em memória de ~5 min por grade. Null em
    /// qualquer falha da fonte (falha não é cacheada); rota válida sem
    /// instruções da fonte volta com Steps null, não é falha.
    /// </summary>
    Task<PublicRouteResponse?> GetRouteAsync(
        double fromLatitude, double fromLongitude,
        double toLatitude, double toLongitude,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Uma faixa do raio de alcance de carro (isócrona de
    /// <paramref name="minutes"/> minutos, só 5/10/15 — validado por
    /// quem chama) a partir da origem já validada/arredondada à grade
    /// de 3 casas. Devolve o envelope público com uma faixa só em
    /// Ranges (quem chama junta as faixas pedidas). Cache em memória
    /// de ~5 min por grade+faixa. Null em qualquer falha da fonte
    /// (falha não é cacheada). Só carro: a TomTom proíbe
    /// pedestrian/bicycle no calculateReachableRange.
    /// </summary>
    Task<PublicReachableRangeResponse?> GetReachableRangeAsync(
        double latitude, double longitude, int minutes,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Seção "TomTom" do appsettings. <see cref="ApiKey"/> é segredo: em
/// produção vem da variável de ambiente TomTom__ApiKey (painel do
/// Render), nunca de arquivo versionado, do front ou do chat. Vazia =
/// trânsito desligado gracioso (a API sobe igual). <see cref="BaseUrl"/>
/// tem o padrão público da TomTom e só existe configurável para teste
/// (stub local) ou troca futura de endpoint — valor inválido derruba
/// só esta funcionalidade (502/503), nunca a API inteira.
/// </summary>
public class TomTomOptions
{
    public const string SectionName = "TomTom";

    public const string DefaultBaseUrl = "https://api.tomtom.com";

    /// <summary>Chave da TomTom (só servidor; vazia = trânsito desligado).</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Base da API da TomTom (sem barra no final; os caminhos são acrescentados).</summary>
    public string BaseUrl { get; set; } = DefaultBaseUrl;

    /// <summary>True quando há chave configurada (espaços não contam).</summary>
    public bool Enabled => !string.IsNullOrWhiteSpace(ApiKey);
}
