using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Trânsito público da Maré (sem login), via TomTom com a chave só no
/// servidor: o front pergunta se a camada está ligada
/// (GET /public/traffic/config), pede os tiles de fluxo/incidentes à
/// própria API (proxy com cache de ~2 min) e o tempo de carro com
/// trânsito (cache de ~5 min por grade de coordenadas). Sem chave no
/// servidor, config responde enabled=false e tile/tempo respondem 503
/// em português — o front esconde a camada e a API sobe normal. A UI
/// exibe a atribuição "Trânsito: TomTom" / "© TomTom" junto ao mapa.
/// Ver seção "Trânsito TomTom" do README.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("public/traffic")]
public class PublicTrafficController(
    TrafficService trafficService,
    IMemoryCache cache) : ControllerBase
{
    // Freio anti-abuso por IP (contagem só em memória — o IP nunca é
    // gravado): tile é o que mais queima cota da TomTom, mas uma tela
    // de mapa pede dezenas de tiles por vista e arrastar/zoom pede
    // mais — 600/min cobre uso real folgado (inclusive rede
    // compartilhada) e corta varredura de tiles. Tempo de carro é
    // clique ocasional com cache de grade: 60/min é folga de sobra.
    private const int MaxTilesPerMinutePerIp = 600;
    private const int MaxDriveTimesPerMinutePerIp = 60;
    // Rota é clique ocasional com cache de grade, igual ao tempo de
    // carro, mas a resposta é maior: 30/min é folga de sobra.
    private const int MaxRoutesPerMinutePerIp = 30;
    // Raio de alcance é clique ocasional, mas um pedido pode disparar
    // até 3 chamadas à TomTom (faixas 5/10/15, cacheadas por grade):
    // 20/min por IP cobre uso real e corta varredura de isócronas.
    private const int MaxReachableRangesPerMinutePerIp = 20;

    private bool TryConsumeBudget(string bucket, int maxPerMinute)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var key = $"traffic:{bucket}:{ip}";
        var used = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });
        if (used + 1 > maxPerMinute)
            return false;
        cache.Set(key, used + 1, TimeSpan.FromMinutes(1));
        return true;
    }

    private IActionResult TooManyRequests(string message) => StatusCode(
        StatusCodes.Status429TooManyRequests, new { error = message });

    /// <summary>
    /// A camada de trânsito está ligada? Só { enabled } — a chave
    /// TomTom nunca sai do servidor. enabled=false (sem chave) = o
    /// front esconde camada e tempo de carro, sem tratar como erro.
    /// </summary>
    [HttpGet("config")]
    [ProducesResponseType(typeof(PublicTrafficConfigResponse), StatusCodes.Status200OK)]
    public ActionResult<PublicTrafficConfigResponse> GetConfig()
    {
        // Curto: ligar a chave no servidor aparece em até 1 min sem
        // martelar a API a cada abertura do mapa.
        Response.Headers.CacheControl = "public, max-age=60";
        return Ok(trafficService.GetConfig());
    }

    /// <summary>
    /// Tile PNG 256×256 de trânsito para sobrepor no mapa:
    /// layer=flow (fluxo relativo ao fluxo livre) ou incidents
    /// (incidentes/atrasos), zoom 0–22 e x/y dentro da grade do zoom
    /// (fora = 400). Proxy da TomTom com cache de ~2 min no servidor e
    /// no navegador. Sem chave = 503; fonte fora/cota estourada = 502,
    /// sempre sem vazar chave nem URL da TomTom.
    /// </summary>
    [HttpGet("tiles/{layer}/{zoom:int}/{x:int}/{y:int}.png")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetTile(string layer, int zoom, int x, int y,
        CancellationToken cancellationToken = default)
    {
        if (!TryConsumeBudget("tiles", MaxTilesPerMinutePerIp))
            return TooManyRequests(
                "Muitos pedidos de trânsito. Aguarde um minuto e tente de novo.");

        var tile = await trafficService.GetTileAsync(layer, zoom, x, y,
            cancellationToken);
        Response.Headers.CacheControl = "public, max-age=120";
        return File(tile, "image/png");
    }

    /// <summary>
    /// Tempo de carro com trânsito da origem ao destino
    /// (?fromLat=&amp;fromLng=&amp;toLat=&amp;toLng=): { minutes,
    /// delayMinutes, distanceKm } da rota mais rápida (TomTom Routing,
    /// traffic=true). Coordenadas são arredondadas a 3 casas no
    /// servidor e a resposta é cacheada ~5 min por grade. Coordenada
    /// faltando/fora do globo ou distância acima de 600 km em linha
    /// reta = 400; sem chave ou fonte fora = 503 gracioso.
    /// </summary>
    [HttpGet("drive-time")]
    [ProducesResponseType(typeof(PublicDriveTimeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PublicDriveTimeResponse>> GetDriveTime(
        [FromQuery] double? fromLat,
        [FromQuery] double? fromLng,
        [FromQuery] double? toLat,
        [FromQuery] double? toLng,
        CancellationToken cancellationToken = default)
    {
        if (!TryConsumeBudget("drive-time", MaxDriveTimesPerMinutePerIp))
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = "Muitos pedidos de tempo de carro. Aguarde um minuto e tente de novo." });

        var result = await trafficService.GetDriveTimeAsync(
            fromLat, fromLng, toLat, toLng, cancellationToken);
        Response.Headers.CacheControl = "public, max-age=300";
        return Ok(result);
    }

    /// <summary>
    /// Rota de carro com trânsito da origem ao destino
    /// (?fromLat=&amp;fromLng=&amp;toLat=&amp;toLng=): resumo
    /// { minutes, delayMinutes, distanceKm } mais points, a linha da
    /// rota ([lat, lng]) para desenhar no mapa da Maré sem sair do
    /// sistema, e steps, o passo a passo das manobras em pt-BR
    /// (instruction, maneuver, street, distâncias em metros etc.;
    /// steps null = fonte sem instruções, a linha continua válida).
    /// Mesmas regras do tempo de carro: grade de 3 casas, cache
    /// ~5 min, máximo de 600 km em linha reta (400), sem chave ou
    /// fonte fora = 503 gracioso.
    /// </summary>
    [HttpGet("route")]
    [ProducesResponseType(typeof(PublicRouteResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PublicRouteResponse>> GetRoute(
        [FromQuery] double? fromLat,
        [FromQuery] double? fromLng,
        [FromQuery] double? toLat,
        [FromQuery] double? toLng,
        CancellationToken cancellationToken = default)
    {
        if (!TryConsumeBudget("route", MaxRoutesPerMinutePerIp))
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = "Muitos pedidos de rota. Aguarde um minuto e tente de novo." });

        var result = await trafficService.GetRouteAsync(
            fromLat, fromLng, toLat, toLng, cancellationToken);
        Response.Headers.CacheControl = "public, max-age=300";
        return Ok(result);
    }

    /// <summary>
    /// Raio de alcance de carro (isócrona com trânsito atual) a
    /// partir da origem (?lat=&amp;lng=&amp;minutes=5,10,15&amp;mode=car):
    /// { mode: "car", center: [lat, lng], ranges: [{ minutes,
    /// boundary: [[lat, lng], ...] }] }, contorno fechado por faixa.
    /// minutes é opcional (omitido = 5,10,15; só esses valores, outro
    /// = 400) e mode é opcional (omitido ou "car"); mode=pedestrian
    /// é 400 porque a TomTom não calcula isócrona para pedestre — a
    /// pé o front desenha círculo estimado rotulado como estimativa,
    /// sem fingir alcance por vias. Origem arredondada a 3 casas,
    /// cache ~5 min por grade+faixa; resposta pode vir parcial (só
    /// as faixas que a fonte entregou); sem chave ou todas as faixas
    /// falhando = 503 gracioso. Atribuição na UI: "Alcance: TomTom".
    /// </summary>
    [HttpGet("reachable-range")]
    [ProducesResponseType(typeof(PublicReachableRangeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PublicReachableRangeResponse>> GetReachableRange(
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        [FromQuery] string? minutes,
        [FromQuery] string? mode,
        CancellationToken cancellationToken = default)
    {
        if (!TryConsumeBudget("reachable-range", MaxReachableRangesPerMinutePerIp))
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = "Muitos pedidos de raio de alcance. Aguarde um minuto e tente de novo." });

        var result = await trafficService.GetReachableRangeAsync(
            lat, lng, minutes, mode, cancellationToken);
        Response.Headers.CacheControl = "public, max-age=300";
        return Ok(result);
    }
}
