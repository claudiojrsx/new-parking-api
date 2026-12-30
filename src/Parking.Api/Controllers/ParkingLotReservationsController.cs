using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Reservas do local do dono autenticado (estacionamento, quiosque ou
/// bar — qualquer tipo): ligar/desligar e definir a capacidade, ver os
/// pedidos e decidir (confirmar/recusar/cancelar/concluir/falta). O
/// pedido nasce do visitante logado em
/// POST /public/parking-lots/{id}/reservations. Local de outro dono:
/// 404; sem login: 401.
/// </summary>
[ApiController]
[Authorize]
[Route("parking-lots/{id:guid}/reservations")]
public class ParkingLotReservationsController(
    ReservationService reservationService,
    StudioBookingService studioBooking) : ControllerBase
{
    private Guid OwnerId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Reservas do local: { items: [...] } com visitorName e
    /// visitorEmail, próximas primeiro (pendentes/confirmadas que
    /// ainda não terminaram) e depois o histórico. Filtros opcionais:
    /// status (pending, confirmed, rejected, cancelled, completed,
    /// noShow ou expired; inválido é 400) e date=YYYY-MM-DD (dia local
    /// America/Sao_Paulo do início da reserva; formato inválido é
    /// 400). Pendente que passou do início sem decisão aparece como
    /// expired. Outro dono: 404.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ReservationListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationListResponse>> GetReservations(
        Guid id, [FromQuery] string? status, [FromQuery] string? date,
        CancellationToken cancellationToken) =>
        Ok(await reservationService.ListForOwnerAsync(
            OwnerId, id, status, date, cancellationToken));

    /// <summary>
    /// Liga/desliga as reservas do local e define a capacidade:
    /// { enabled, capacity } (capacity de 1 a 200 — vagas reserváveis
    /// por horário no estacionamento, mesas no quiosque/bar). No
    /// estúdio de beleza aceita também a agenda de verdade:
    /// { studioBookingEnabled?, studioAutoConfirm?, slotStepMinutes?
    /// (5/10/15/20/30/60), minLeadMinutes? (0–10080) } — omitido
    /// preserva; ligar a agenda exige Pro, desligar é sempre
    /// permitido. Devolve { reservationsEnabled, reservationCapacity,
    /// studioBookingEnabled, studioAutoConfirm, slotStepMinutes,
    /// minLeadMinutes }. Desligar não cancela pedidos existentes (dá
    /// para decidir sobre eles); só pedidos novos param. Campo
    /// obrigatório omitido ou valor fora da faixa: 400. Outro dono: 404.
    /// </summary>
    [HttpPut("settings")]
    [ProducesResponseType(typeof(ReservationSettingsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationSettingsResponse>> UpdateSettings(
        Guid id, UpdateReservationSettingsRequest request,
        CancellationToken cancellationToken) =>
        Ok(await reservationService.UpdateSettingsAsync(
            OwnerId, id, request, cancellationToken));

    /// <summary>
    /// Confirma um pedido pendente e avisa o visitante. Reserva não
    /// pendente (inclusive expirada): 400. Outro dono ou reserva de
    /// outro local: 404. Devolve o DTO atualizado.
    /// </summary>
    [HttpPost("{reservationId:guid}/confirm")]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> Confirm(Guid id,
        Guid reservationId, CancellationToken cancellationToken) =>
        Ok(await reservationService.ConfirmAsync(
            OwnerId, id, reservationId, cancellationToken));

    /// <summary>
    /// Recusa um pedido pendente: { reason } obrigatório (vai para
    /// statusReason e para o aviso ao visitante). Sem motivo ou
    /// reserva não pendente: 400. Outro dono ou reserva de outro
    /// local: 404. Devolve o DTO atualizado.
    /// </summary>
    [HttpPost("{reservationId:guid}/reject")]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> Reject(Guid id,
        Guid reservationId, ReservationReasonRequest request,
        CancellationToken cancellationToken) =>
        Ok(await reservationService.RejectAsync(
            OwnerId, id, reservationId, request, cancellationToken));

    /// <summary>
    /// Cancela uma reserva pendente/confirmada antes do início:
    /// { reason } opcional. Depois do início ou status final: 400.
    /// Avisa o visitante. Outro dono ou reserva de outro local: 404.
    /// Devolve o DTO atualizado.
    /// </summary>
    [HttpPost("{reservationId:guid}/cancel")]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> Cancel(Guid id,
        Guid reservationId, ReservationReasonRequest request,
        CancellationToken cancellationToken) =>
        Ok(await reservationService.CancelByOwnerAsync(
            OwnerId, id, reservationId, request, cancellationToken));

    /// <summary>
    /// Marca que a pessoa veio: só reserva confirmada, depois do
    /// início. Antes do início ou outro status: 400. Outro dono ou
    /// reserva de outro local: 404. Devolve o DTO atualizado.
    /// </summary>
    [HttpPost("{reservationId:guid}/complete")]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> Complete(Guid id,
        Guid reservationId, CancellationToken cancellationToken) =>
        Ok(await reservationService.CompleteAsync(
            OwnerId, id, reservationId, cancellationToken));

    /// <summary>
    /// Marca que a pessoa não apareceu (no-show): só reserva
    /// confirmada, depois do início. Antes do início ou outro status:
    /// 400. Outro dono ou reserva de outro local: 404. Devolve o DTO
    /// atualizado.
    /// </summary>
    [HttpPost("{reservationId:guid}/no-show")]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> NoShow(Guid id,
        Guid reservationId, CancellationToken cancellationToken) =>
        Ok(await reservationService.MarkNoShowAsync(
            OwnerId, id, reservationId, cancellationToken));
    /// <summary>
    /// Remarca um agendamento de estúdio pendente/confirmado futuro:
    /// { startsAtUtc (novo início, slot livre da grade, em até 30
    /// dias), professionalId? (omitido mantém; o novo precisa atender
    /// o serviço) }. Avisa o cliente e devolve o DTO atualizado.
    /// Reserva genérica, status final ou já começada: 400. Outro dono
    /// ou reserva de outro local: 404.
    /// </summary>
    [HttpPost("{reservationId:guid}/reschedule")]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> Reschedule(Guid id,
        Guid reservationId, RescheduleReservationRequest request,
        CancellationToken cancellationToken) =>
        Ok(await studioBooking.RescheduleAsync(
            OwnerId, id, reservationId, request, cancellationToken));

}
