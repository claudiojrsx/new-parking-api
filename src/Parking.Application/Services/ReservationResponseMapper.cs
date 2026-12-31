using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// DTO da reserva num lugar só: ReservationService (genérica, listas,
/// decisões) e StudioBookingService (agendamento/remarcação) devolvem
/// exatamente a mesma forma, incluindo os campos de estúdio
/// (serviceId/professionalId + snapshots; null na reserva genérica).
/// </summary>
internal static class ReservationResponseMapper
{
    public static ReservationResponse ToResponse(Reservation reservation,
        ParkingLot lot, string visitorName, string? visitorEmail,
        string? customerAvatarUrl = null) => new(
        reservation.Id, lot.Id, lot.Name, OwnerAccess.PlaceTypeCode(lot.Type),
        AsUtc(reservation.StartsAtUtc), AsUtc(reservation.EndsAtUtc),
        reservation.DurationMinutes, reservation.PartySize,
        reservation.Phone, reservation.Note, reservation.Status,
        reservation.StatusReason, visitorName,
        AsUtc(reservation.CreatedAtUtc), visitorEmail,
        reservation.ServiceId, reservation.ProfessionalId,
        reservation.ServiceName, reservation.ServiceDurationMinutes,
        reservation.ServicePrice, reservation.ProfessionalName,
        ServicesOf(reservation), customerAvatarUrl);

    /// <summary>
    /// Serviços do agendamento com snapshot, na ordem escolhida.
    /// Agendamento antigo (antes da tabela de itens) ou coleção não
    /// carregada cai no resumo legado: um item só, com nome/duração/
    /// preço gravados na reserva. Reserva genérica: lista vazia.
    /// </summary>
    private static IReadOnlyList<ReservationServiceResponse> ServicesOf(
        Reservation reservation)
    {
        if (reservation.Services.Count > 0)
            return reservation.Services
                .OrderBy(item => item.SortOrder)
                .Select(item => new ReservationServiceResponse(
                    item.MenuItemId, item.ServiceName,
                    item.DurationMinutes, item.Price))
                .ToList();
        if (!reservation.IsStudioBooking)
            return [];
        return [new ReservationServiceResponse(
            reservation.ServiceId, reservation.ServiceName!,
            reservation.ServiceDurationMinutes ?? reservation.DurationMinutes,
            reservation.ServicePrice ?? 0)];
    }

    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
