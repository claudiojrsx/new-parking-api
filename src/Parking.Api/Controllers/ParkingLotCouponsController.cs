using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Cupons do local do dono autenticado (estacionamento, quiosque ou bar —
/// qualquer tipo, até 20 campanhas por local): o dono anuncia a vantagem com
/// janela de validade e limite opcional de cupons <b>pegos</b>, o visitante
/// pega um código sem login (rotas públicas) e o dono valida/resgata o
/// código aqui no balcão. Local de outro dono: 404; sem login: 401.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots/{id:guid}/coupons")]
public class ParkingLotCouponsController(CouponService couponService) : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Campanhas do local com contadores (claimedCount, redeemedCount,
    /// remainingCount — null sem limite), pointsCost (null = campanha
    /// normal; preenchido = recompensa de pontos), pointsIssued (pontos
    /// já emitidos por cupons validados da campanha) e status calculado (active,
    /// paused, scheduled, expired ou exhausted), mais recentes primeiro.
    /// Sem campanha cadastrada, lista vazia. Outro dono: 404.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CouponCampaignResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<CouponCampaignResponse>>> GetCoupons(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await couponService.ListMineAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Cria uma campanha (máximo de 20 por local). title de 3 a 80
    /// caracteres; description/regras opcional até 300; endsAt obrigatório
    /// e futuro para campanha ativa; startsAt opcional (omitido = vale
    /// desde já) e antes do fim; usageLimit é o limite total de cupons
    /// pegos (1–100000, null/omitido = sem limite); isActive omitido assume
    /// true; pointsCost opcional (null/0 = campanha normal; 10–10000 =
    /// recompensa de pontos de fidelidade, só logado com saldo pega).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(CouponCampaignResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CouponCampaignResponse>> CreateCoupon(Guid id,
        UpsertCouponCampaignRequest request, CancellationToken cancellationToken)
    {
        var response = await couponService.CreateAsync(OwnerId, id, request,
            cancellationToken);
        return Created($"/parking-lots/{id}/coupons/{response.Id}", response);
    }

    /// <summary>
    /// Valida/resgata um código no balcão: { "code": "MARE-XXXX-XXXX" }
    /// (maiúsculas/espaços/hífens opcionais). Responde sempre 200 com
    /// status + mensagem em português para a tela mostrar: redeemed
    /// (resgatado agora, uso único), alreadyUsed, expired, exhausted,
    /// notFound, wrongPlace (cupom de outro local), notStarted ou paused.
    /// Código vazio é 400; local de outro dono é 404. Cupom vinculado a
    /// uma conta rende +10 pontos de fidelidade para ela (uma vez por
    /// cupom; anônimo não gera).
    /// </summary>
    [HttpPost("validate")]
    [ProducesResponseType(typeof(ValidateCouponResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ValidateCouponResponse>> ValidateCoupon(Guid id,
        ValidateCouponRequest request, CancellationToken cancellationToken) =>
        Ok(await couponService.ValidateAsync(OwnerId, id, request, cancellationToken));

    /// <summary>
    /// Edita uma campanha (substitui os campos; mesmas validações da
    /// criação; isActive omitido preserva o estado). Reduzir o limite
    /// abaixo dos já pegos deixa a campanha exhausted (ninguém pega mais).
    /// Campanha de outro local: 404.
    /// </summary>
    [HttpPut("{campaignId:guid}")]
    [ProducesResponseType(typeof(CouponCampaignResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CouponCampaignResponse>> UpdateCoupon(Guid id,
        Guid campaignId, UpsertCouponCampaignRequest request,
        CancellationToken cancellationToken) =>
        Ok(await couponService.UpdateAsync(OwnerId, id, campaignId, request,
            cancellationToken));

    /// <summary>
    /// Pausa/reativa a campanha: { "isActive": false|true }. Pausada some
    /// do público e a validação responde paused (códigos já pegos voltam a
    /// valer ao reativar dentro da janela). Reativar campanha vencida é
    /// 400 — edite o endsAt para estender.
    /// </summary>
    [HttpPatch("{campaignId:guid}/active")]
    [ProducesResponseType(typeof(CouponCampaignResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CouponCampaignResponse>> SetCouponActive(Guid id,
        Guid campaignId, SetCouponCampaignActiveRequest request,
        CancellationToken cancellationToken) =>
        Ok(await couponService.SetActiveAsync(OwnerId, id, campaignId, request,
            cancellationToken));

    /// <summary>Exclui a campanha; os cupons já pegos dela são excluídos junto.</summary>
    [HttpDelete("{campaignId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteCoupon(Guid id, Guid campaignId,
        CancellationToken cancellationToken)
    {
        await couponService.DeleteAsync(OwnerId, id, campaignId, cancellationToken);
        return NoContent();
    }
}
