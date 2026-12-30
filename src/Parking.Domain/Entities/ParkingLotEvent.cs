using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Tipos de interação pública medidos no painel do dono. Os códigos da API
/// (searchImpression, detailView etc.) são mapeados na Application — o
/// Domain não conhece JSON.
/// </summary>
public enum ParkingLotEventType
{
    SearchImpression = 1,
    DetailView = 2,
    DirectionsClick = 3,
    WhatsAppClick = 4,
    CallClick = 5,
    ShareClick = 6,
    /// <summary>Visitante favoritou o estacionamento (só ao favoritar, não ao desfavoritar).</summary>
    FavoriteClick = 7,
    /// <summary>Visitante abriu o cardápio do quiosque/bar (menuView na API).</summary>
    MenuView = 8,
    /// <summary>Visitante assistiu à câmera pública do local (cameraView na API).</summary>
    CameraView = 9,
    /// <summary>
    /// Visitante pegou um cupom do local (couponClaim nas métricas).
    /// Registrado só pelo servidor, no claim de verdade — o endpoint
    /// público de eventos recusa este tipo.
    /// </summary>
    CouponClaim = 10,
    /// <summary>
    /// Dono validou/resgatou um cupom no balcão (couponRedeem nas
    /// métricas). Registrado só pelo servidor, no resgate de verdade — o
    /// endpoint público de eventos recusa este tipo.
    /// </summary>
    CouponRedeem = 11,
    /// <summary>Visitante abriu a agenda de eventos do local (eventView na API).</summary>
    EventView = 12,
    /// <summary>
    /// Visitante pediu uma reserva no local (reservationRequest nas
    /// métricas). Registrado só pelo servidor, no pedido de verdade — o
    /// endpoint público de eventos recusa este tipo.
    /// </summary>
    ReservationRequest = 13,
    /// <summary>
    /// Cliente fez um pedido pela comanda digital (menuOrder nas
    /// métricas). Registrado só pelo servidor, no pedido de verdade —
    /// o endpoint público de eventos recusa este tipo.
    /// </summary>
    MenuOrder = 14,
}

/// <summary>
/// Evento de métrica de um estacionamento: apareceu na busca, detalhe
/// aberto, toque em "Como chegar"/WhatsApp/Ligar/Compartilhar/Favoritar.
///
/// De propósito NÃO guarda nenhum dado pessoal: sem IP, sem user-agent,
/// sem cookie, sem identificador de visitante — só o estacionamento, o
/// tipo e o instante (UTC). É métrica de produto para o dono enxergar
/// retorno, não auditoria: um robô pode inflar os números.
/// </summary>
public class ParkingLotEvent
{
    private ParkingLotEvent() { } // EF Core

    private ParkingLotEvent(Guid parkingLotId, ParkingLotEventType type, DateTime occurredAtUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Type = type;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public ParkingLotEventType Type { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public static ParkingLotEvent Create(Guid parkingLotId, ParkingLotEventType type,
        DateTime occurredAtUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Estacionamento é obrigatório.");
        if (!Enum.IsDefined(type))
            throw new DomainException("Tipo de evento inválido.");

        return new ParkingLotEvent(parkingLotId, type,
            DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc));
    }
}
