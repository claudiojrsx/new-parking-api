using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Reservas da conta visitante (/me/reservations): acompanhar os
/// pedidos feitos nos locais e cancelar antes do horário. Só da
/// própria conta (id do JWT): reserva alheia responde 404 e sem token
/// é 401. A decisão do dono (confirmar/recusar/cancelar) avisa pela
/// central de alertas (categoria reservations).
/// </summary>
[ApiController]
[Authorize]
[Route("me/reservations")]
public class MeReservationsController(ReservationService reservationService)
    : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Reservas da conta: { items: [...] } com placeName/placeType,
    /// próximas primeiro (pendentes/confirmadas que ainda não
    /// terminaram, início mais perto primeiro) e depois o histórico
    /// (início mais recente primeiro). status: pending, confirmed,
    /// rejected, cancelled, completed, noShow ou expired (pendente que
    /// passou do início sem decisão expira ao listar).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ReservationListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ReservationListResponse>> ListMine(
        CancellationToken cancellationToken) =>
        Ok(await reservationService.ListMineAsync(UserId, cancellationToken));

    /// <summary>
    /// Cancela a própria reserva pendente/confirmada, antes do início,
    /// e devolve o DTO atualizado (status cancelled). Depois do início
    /// ou status final (recusada/cancelada/concluída/falta/expirada):
    /// 400 { error }. Reserva de outra conta/inexistente: 404. O dono
    /// do local é avisado na central.
    /// </summary>
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> CancelMine(Guid id,
        CancellationToken cancellationToken) =>
        Ok(await reservationService.CancelMineAsync(
            UserId, id, cancellationToken));
}
