using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Pedido de reserva de mesa/vaga num local público — a única rota
/// "pública" que exige login: reserva é da conta (o dono precisa saber
/// quem pediu e avisar a decisão), então anônimo é 401, diferente do
/// cupom/avaliação. Controller separado do
/// <see cref="PublicParkingLotsController"/> porque lá a classe é
/// AllowAnonymous e o Authorize da ação seria ignorado.
/// </summary>
[ApiController]
[Authorize]
[Route("public/parking-lots/{id:guid}/reservations")]
public class PublicReservationsController(ReservationService reservationService)
    : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    /// <summary>
    /// Pede uma reserva no local: { startsAtUtc (ISO 8601 UTC, futuro e
    /// em até 30 dias), durationMinutes (60, 120, 180 ou 240),
    /// partySize (1–20 pessoas), phone? (8–20 caracteres: dígitos,
    /// espaços e +()-), note? (até 300 caracteres) }. Nasce "pending",
    /// aguardando o dono confirmar/recusar (aviso na central dos dois
    /// lados). Local inexistente/inativo/não aprovado: 404. Reservas
    /// desligadas no local, dono reservando o próprio local, início no
    /// passado ou além de 30 dias, duração/grupo/telefone inválidos,
    /// horário fora do funcionamento cadastrado (o intervalo inteiro
    /// precisa caber, incl. virada de madrugada e 24 horas; sem
    /// horário cadastrado qualquer horário vale) e horário lotado
    /// (capacidade do local já consumida por pendentes/confirmadas
    /// sobrepostas — vagas = partySize no estacionamento, 1 mesa por
    /// reserva no quiosque/bar): 400 { error } em português. Sem login:
    /// 401. Os DTOs públicos do local trazem reservationsEnabled e
    /// reservationCapacity para a tela decidir se mostra "Reservar".
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ReservationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationResponse>> CreateReservation(
        Guid id, CreateReservationRequest request,
        CancellationToken cancellationToken)
    {
        var response = await reservationService.CreateAsync(
            UserId, id, request, cancellationToken);
        return Created($"/me/reservations/{response.Id}", response);
    }
}
