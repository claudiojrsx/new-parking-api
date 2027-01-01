using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Comanda digital do local do dono autenticado (quiosque, bar,
/// pizzaria, café, sorveteria, padaria e churrascaria; perfumaria fora): configuração (ligar/desligar, modo de
/// validação, código curto), mesas com QR e a fila de pedidos
/// (aceitar/pronto/entregue/recusar/cancelar). Recurso Pro/Multi:
/// ligar/configurar/aceitar exige Pro (403 nomeando o Pro); desligar,
/// listar e concluir/recusar/cancelar pedido existente é sempre
/// permitido. Local de outro dono: 404; tipo sem comida: 400; sem
/// login: 401.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots/{id:guid}")]
public class ParkingLotMenuOrdersController(MenuOrderService menuOrderService)
    : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Configuração da comanda: { enabled, validationMode,
    /// codeValidHours, hasCode, codeExpiresAtUtc, pixMode, hasPixKey,
    /// pixKeyMasked, pixReceiverName, pixReceiverCity }. Código e
    /// chave Pix inteiros nunca voltam aqui. Outro dono: 404.
    /// </summary>
    [HttpGet("menu-orders/settings")]
    [ProducesResponseType(typeof(MenuOrderSettingsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderSettingsResponse>> GetSettings(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.GetSettingsAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Liga/desliga e configura: { enabled, validationMode
    /// (code|tableQr|both), codeValidHours? (1–168; omitido preserva;
    /// sem validade, o código vale até trocar), pixMode?
    /// (off|optional|required), pixKey?, clearPixKey?,
    /// pixReceiverName?, pixReceiverCity? }. Pix: omitido preserva,
    /// pixKey vazia ou clearPixKey apaga a chave; ligar exige chave
    /// válida + nome + cidade. A chave nunca volta inteira (só
    /// pixKeyMasked). Ligar/configurar exige Pro; desligar é sempre
    /// permitido. Devolve a configuração.
    /// </summary>
    [HttpPut("menu-orders/settings")]
    [ProducesResponseType(typeof(MenuOrderSettingsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderSettingsResponse>> UpdateSettings(
        Guid id, UpdateMenuOrderSettingsRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuOrderService.UpdateSettingsAsync(
            OwnerId, id, request, cancellationToken));

    /// <summary>
    /// Gera/troca o código curto do local (exige Pro): { code,
    /// codeExpiresAtUtc } — única vez que o código aparece. O anterior
    /// e as validações abertas com ele morrem na hora.
    /// </summary>
    [HttpPost("menu-orders/settings/code/regenerate")]
    [ProducesResponseType(typeof(MenuOrderCodeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderCodeResponse>> RegenerateCode(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.RegenerateCodeAsync(
            OwnerId, id, cancellationToken));

    /// <summary>Mesas do local: { items: [...] } na ordem de criação, sem token.</summary>
    [HttpGet("menu-order-tables")]
    [ProducesResponseType(typeof(MenuOrderTableListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderTableListResponse>> ListTables(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.ListTablesAsync(OwnerId, id, cancellationToken));

    /// <summary>
    /// Cria mesa (exige Pro, teto de 100): { name } → { table, token,
    /// orderUrlPath }. O token do QR só aparece nesta resposta;
    /// orderUrlPath é o link do QR (/local/{id}?mesa={token}).
    /// </summary>
    [HttpPost("menu-order-tables")]
    [ProducesResponseType(typeof(MenuOrderTableTokenResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderTableTokenResponse>> CreateTable(
        Guid id, CreateMenuOrderTableRequest request,
        CancellationToken cancellationToken)
    {
        var response = await menuOrderService.CreateTableAsync(
            OwnerId, id, request, cancellationToken);
        return Created($"/parking-lots/{id}/menu-order-tables/{response.Table.Id}",
            response);
    }

    /// <summary>
    /// Edita mesa: { name?, isActive? } (omitido preserva). Desativar é
    /// sempre permitido; renomear/reativar exige Pro. Mesa de outro
    /// local: 404.
    /// </summary>
    [HttpPut("menu-order-tables/{tableId:guid}")]
    [ProducesResponseType(typeof(MenuOrderTableResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderTableResponse>> UpdateTable(
        Guid id, Guid tableId, UpdateMenuOrderTableRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuOrderService.UpdateTableAsync(
            OwnerId, id, tableId, request, cancellationToken));

    /// <summary>
    /// Exclui a mesa (sempre permitido): o QR morre e as validações
    /// abertas nela caem. Pedidos antigos ficam com o nome congelado.
    /// </summary>
    [HttpDelete("menu-order-tables/{tableId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteTable(
        Guid id, Guid tableId, CancellationToken cancellationToken)
    {
        await menuOrderService.DeleteTableAsync(
            OwnerId, id, tableId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Regenera o token do QR da mesa (exige Pro): { table, token,
    /// orderUrlPath }. O QR antigo deixa de validar na hora.
    /// </summary>
    [HttpPost("menu-order-tables/{tableId:guid}/regenerate-token")]
    [ProducesResponseType(typeof(MenuOrderTableTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderTableTokenResponse>>
        RegenerateTableToken(Guid id, Guid tableId,
            CancellationToken cancellationToken) =>
        Ok(await menuOrderService.RegenerateTableTokenAsync(
            OwnerId, id, tableId, cancellationToken));

    /// <summary>
    /// Fila + histórico do dia: { items: [...] } com customerName.
    /// Sem date: abertos de qualquer dia + finalizados de hoje; com
    /// date=YYYY-MM-DD: só aquele dia. status opcional (received,
    /// accepted, ready, delivered, rejected, cancelled; inválido 400).
    /// </summary>
    [HttpGet("menu-orders")]
    [ProducesResponseType(typeof(MenuOrderListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderListResponse>> ListOrders(
        Guid id, [FromQuery] string? status, [FromQuery] string? date,
        CancellationToken cancellationToken) =>
        Ok(await menuOrderService.ListForOwnerAsync(
            OwnerId, id, status, date, cancellationToken));

    /// <summary>Aceita o pedido recebido (exige Pro). Transição inválida: 400.</summary>
    [HttpPost("menu-orders/{orderId:guid}/accept")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> Accept(
        Guid id, Guid orderId, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.AcceptAsync(
            OwnerId, id, orderId, cancellationToken));

    /// <summary>Marca o pedido aceito como pronto. Transição inválida: 400.</summary>
    [HttpPost("menu-orders/{orderId:guid}/ready")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> MarkReady(
        Guid id, Guid orderId, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.MarkReadyAsync(
            OwnerId, id, orderId, cancellationToken));

    /// <summary>
    /// Marca o pedido pronto como entregue (rende +10 pontos ao
    /// cliente). Transição inválida: 400.
    /// </summary>
    [HttpPost("menu-orders/{orderId:guid}/deliver")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> Deliver(
        Guid id, Guid orderId, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.DeliverAsync(
            OwnerId, id, orderId, cancellationToken));

    /// <summary>Recusa pedido recebido/aceito: { reason } obrigatório.</summary>
    [HttpPost("menu-orders/{orderId:guid}/reject")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> Reject(
        Guid id, Guid orderId, MenuOrderReasonRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuOrderService.RejectAsync(
            OwnerId, id, orderId, request, cancellationToken));

    /// <summary>Cancela pedido em aberto: { reason? } opcional.</summary>
    [HttpPost("menu-orders/{orderId:guid}/cancel")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> Cancel(
        Guid id, Guid orderId, MenuOrderReasonRequest request,
        CancellationToken cancellationToken) =>
        Ok(await menuOrderService.CancelByOwnerAsync(
            OwnerId, id, orderId, request, cancellationToken));

    /// <summary>
    /// Confirma o recebimento do pedido inteiro (Pix conferido no
    /// banco do dono, ou dinheiro no balcão): unpaid/
    /// awaitingConfirmation → paid. Pedido dividido confirma parte a
    /// parte. Outro dono: 404.
    /// </summary>
    [HttpPost("menu-orders/{orderId:guid}/payment/confirm")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> ConfirmPayment(
        Guid id, Guid orderId, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.ConfirmPaymentAsync(
            OwnerId, id, orderId, cancellationToken));

    /// <summary>
    /// Marca estorno manual feito por fora (o sistema não move
    /// dinheiro): paid/awaitingConfirmation → refundedManual,
    /// encerrando o refundPending. Outro dono: 404.
    /// </summary>
    [HttpPost("menu-orders/{orderId:guid}/payment/refund-manual")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> RefundManual(
        Guid id, Guid orderId, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.RefundManualAsync(
            OwnerId, id, orderId, cancellationToken));

    /// <summary>
    /// Confirma o recebimento de uma parte da divisão. Parte de outro
    /// pedido: 404.
    /// </summary>
    [HttpPost("menu-orders/{orderId:guid}/split/{partId:guid}/confirm")]
    [ProducesResponseType(typeof(MenuOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MenuOrderResponse>> ConfirmSplitPart(
        Guid id, Guid orderId, Guid partId, CancellationToken cancellationToken) =>
        Ok(await menuOrderService.ConfirmSplitPartAsync(
            OwnerId, id, orderId, partId, cancellationToken));
}
