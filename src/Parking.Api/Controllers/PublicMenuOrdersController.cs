using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Comanda digital do lado do cliente: estado público do local (sem
/// login), validação de presença e pedido (logado — o dono precisa
/// saber quem pediu e avisar o andamento), meus pedidos e cancelamento.
/// Controller separado do público geral porque validar/pedir exigem
/// conta (anônimo é 401); só o estado é AllowAnonymous.
/// </summary>
[ApiController]
[Authorize]
public class PublicMenuOrdersController(MenuOrderService menuOrderService)
    : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Estado da comanda do local, sem login e sem vazar código/token:
    /// { enabled, validationMode, unavailableReason?, tablesEnabled }.
    /// unavailableReason: disabled | plan | noMenu. Local inexistente/
    /// inativo/não aprovado ou sem comida: 404.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("public/parking-lots/{id:guid}/menu-ordering")]
    [ProducesResponseType(typeof(PublicMenuOrderingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicMenuOrderingResponse>> GetState(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.GetPublicStateAsync(id, cancellationToken));

    /// <summary>
    /// Valida a presença no local (logado): { code? | tableToken? } —
    /// código curto do local ou token do QR da mesa (o link do QR é
    /// /local/{id}?mesa={token}; o front lê e manda o token aqui). Sem
    /// nenhum dos dois, reserva de mesa confirmada valendo agora libera
    /// automaticamente. Sucesso: { validUntilUtc, tableName? } com
    /// sessão de 4 horas. Código/QR errado ou vencido: 400.
    /// </summary>
    [HttpPost("public/parking-lots/{id:guid}/menu-ordering/validate")]
    [ProducesResponseType(typeof(MenuOrderingValidationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderingValidationResponse>> Validate(
        Guid id, ValidateMenuOrderingRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuOrderService.ValidateAsync(
            UserId, id, request, cancellationToken));

    /// <summary>
    /// Faz o pedido (logado, com validação vigente): { items:
    /// [{ menuItemId, quantity, note? }], note? } → pedido "received"
    /// (201). Item esgotado, item "consultar" (preço 0), tetos e
    /// anti-spam: 400 em português. Sem validação válida: 400 pedindo
    /// para validar a presença.
    /// </summary>
    [HttpPost("public/parking-lots/{id:guid}/menu-orders")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> CreateOrder(
        Guid id, CreateMenuOrderRequest request,
        CancellationToken cancellationToken)
    {
        var response = await menuOrderService.CreateOrderAsync(
            UserId, id, request, cancellationToken);
        return Created($"/me/menu-orders/{response.Id}", response);
    }

    /// <summary>Meus pedidos: { items: [...] } recentes primeiro (customerName null).</summary>
    [HttpGet("me/menu-orders")]
    [ProducesResponseType(typeof(MenuOrderListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MenuOrderListResponse>> ListMine(
        CancellationToken cancellationToken) =>
        Ok(await menuOrderService.ListMineAsync(UserId, cancellationToken));

    /// <summary>
    /// Cancela o próprio pedido, só antes do aceite. Já aceito: 400.
    /// Pedido de outra conta: 404.
    /// </summary>
    [HttpPost("me/menu-orders/{id:guid}/cancel")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> CancelMine(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.CancelMineAsync(UserId, id, cancellationToken));
}
