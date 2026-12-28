using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Cupons do visitante (sem login), fora do contexto de um local: o status
/// dos códigos guardados no aparelho, para a tela "meus cupons". As
/// campanhas de um local e o pegar cupom ficam em
/// /public/parking-lots/{id}/coupons.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("public/coupons")]
public class PublicCouponsController(
    CouponService couponService, IMemoryCache cache) : ControllerBase
{
    // Mesmo orçamento anti-abuso do claim (30/min por IP, só em memória —
    // o IP nunca é gravado): a chave é a mesma do PublicParkingLotsController,
    // então claim e status dividem o limite. Contenção de abuso óbvio
    // (enumeração de códigos), não antifraude.
    private const int MaxCouponCallsPerMinutePerIp = 30;

    private bool TryConsumeCouponBudget()
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var key = $"coupons:{ip}";
        var used = cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });
        if (used + 1 > MaxCouponCallsPerMinutePerIp)
            return false;
        cache.Set(key, used + 1, TimeSpan.FromMinutes(1));
        return true;
    }

    /// <summary>
    /// Status de vários códigos de uma vez: { "codes": ["MARE-...", ...] }
    /// (máximo de 100; maiúsculas/espaços/hífens opcionais). Conhecidos
    /// voltam com local/campanha e status claimed, redeemed, expired ou
    /// paused, na ordem pedida; desconhecidos são omitidos (o front limpa
    /// os códigos mortos comparando o que pediu com o que voltou). Lista
    /// vazia ou acima do teto é 400.
    /// </summary>
    [HttpPost("status")]
    [ProducesResponseType(typeof(IReadOnlyList<CouponClaimResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<IReadOnlyList<CouponClaimResponse>>> Status(
        CouponStatusRequest request, CancellationToken cancellationToken)
    {
        if (!TryConsumeCouponBudget())
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = "Muitas consultas de cupom. Aguarde um minuto e tente de novo." });
        return Ok(await couponService.StatusAsync(request, cancellationToken));
    }
}
