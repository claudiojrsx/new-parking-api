using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

/// <summary>
/// Agenda pública do estúdio de beleza, sem login: o que dá para
/// agendar (serviços disponíveis, profissionais ativos, passo/
/// antecedência) e a grade de horários livres de um dia. Só estúdio
/// público — outro tipo, inativo ou não aprovado é 404. O agendamento
/// em si exige conta e vai pelo POST /public/parking-lots/{id}/
/// reservations com serviceId/serviceIds (ver PublicReservationsController).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("public/parking-lots/{id:guid}/studio-booking")]
public class PublicStudioBookingController(StudioBookingService studioBooking)
    : ControllerBase
{
    /// <summary>
    /// Agenda do estúdio: { placeId, enabled, autoConfirm,
    /// slotStepMinutes, minLeadMinutes, maxAdvanceDays: 30, services,
    /// professionals, unavailableReason }. enabled só é true quando
    /// dá para agendar de verdade; senão unavailableReason é
    /// "disabled", "plan", "noServices", "noProfessionals" ou
    /// "noHours". services = só disponíveis; professionals = só
    /// ativos (serviceIds vazio = atende todos).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(StudioBookingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioBookingResponse>> GetBooking(
        Guid id, CancellationToken cancellationToken) =>
        Ok(await studioBooking.GetPublicBookingAsync(id, cancellationToken));

    /// <summary>
    /// Horários livres: ?serviceIds=id1,id2&amp;professionalId=&amp;date=YYYY-MM-DD
    /// (dia local America/Sao_Paulo do início; vários serviços somam
    /// a duração e só entra profissional que atende todos).
    /// ?serviceId= sozinho continua valendo (cliente antigo). Sem
    /// professionalId = qualquer profissional que atende (um slot por
    /// início, o livre de menor sortOrder). Devolve { date, serviceId
    /// (primeiro), serviceIds, durationMinutes (total), totalPrice,
    /// slots: [{ startsAtUtc, endsAtUtc, professionalId,
    /// professionalName }] }. Agenda indisponível,
    /// serviço/profissional inválido ou data fora da janela (passado
    /// ou além de 30 dias): 400 { error } em português.
    /// </summary>
    [HttpGet("slots")]
    [ProducesResponseType(typeof(StudioSlotsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudioSlotsResponse>> GetSlots(
        Guid id, [FromQuery] Guid? serviceId,
        [FromQuery] string[]? serviceIds,
        [FromQuery] Guid? professionalId, [FromQuery] string? date,
        CancellationToken cancellationToken) =>
        Ok(await studioBooking.GetPublicSlotsAsync(
            id, ParseServiceIds(serviceId, serviceIds), professionalId, date,
            cancellationToken));

    /// <summary>
    /// serviceIds vem como "id1,id2" (e/ou repetido na query);
    /// serviceId sozinho é o cliente antigo. Id malformado vira lista
    /// vazia e o serviço responde o 400 em português.
    /// </summary>
    private static IReadOnlyList<Guid> ParseServiceIds(
        Guid? serviceId, string[]? serviceIds)
    {
        var parsed = new List<Guid>();
        foreach (var raw in serviceIds ?? [])
        {
            foreach (var part in raw.Split(',',
                         StringSplitOptions.RemoveEmptyEntries
                         | StringSplitOptions.TrimEntries))
            {
                if (!Guid.TryParse(part, out var parsedId))
                    return [];
                parsed.Add(parsedId);
            }
        }
        if (parsed.Count > 0)
            return parsed;
        return serviceId is { } single && single != Guid.Empty
            ? [single]
            : [];
    }
}
