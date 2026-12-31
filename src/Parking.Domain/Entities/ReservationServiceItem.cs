namespace Parking.Domain.Entities;

/// <summary>
/// Snapshot de UM serviço de um agendamento de estúdio de beleza
/// (30/12/2026: o cliente pode escolher vários serviços no mesmo
/// atendimento — corte + barba, por exemplo). Uma linha por serviço,
/// na ordem escolhida (<see cref="SortOrder"/>), com nome/duração/
/// preço congelados no ato do agendamento: editar ou excluir o
/// serviço depois não reescreve o histórico (a FK
/// <see cref="MenuItemId"/> vira null na exclusão — SetNull no
/// PostgreSQL; no SQL Server a Application desvincula antes, mesmo
/// desenho de <see cref="Reservation.ServiceId"/>).
///
/// As colunas legadas da reserva continuam valendo como resumo:
/// ServiceId = primeiro serviço, ServiceName = nomes unidos com
/// " + ", ServiceDurationMinutes/ServicePrice = totais. É o que
/// mantém grade, remarcação, avisos e clientes antigos funcionando
/// sem conhecer esta tabela.
/// </summary>
public class ReservationServiceItem
{
    private ReservationServiceItem() { } // EF Core

    internal ReservationServiceItem(Guid reservationId, Guid? menuItemId,
        string serviceName, int durationMinutes, decimal price, int sortOrder)
    {
        Id = Guid.NewGuid();
        ReservationId = reservationId;
        MenuItemId = menuItemId;
        ServiceName = serviceName;
        DurationMinutes = durationMinutes;
        Price = price;
        SortOrder = sortOrder;
    }

    public Guid Id { get; private set; }
    public Guid ReservationId { get; private set; }

    /// <summary>Serviço (MenuItem); null se ele for excluído depois.</summary>
    public Guid? MenuItemId { get; private set; }

    /// <summary>Snapshot do nome do serviço no ato do agendamento.</summary>
    public string ServiceName { get; private set; } = string.Empty;

    /// <summary>Snapshot da duração do serviço (5–480).</summary>
    public int DurationMinutes { get; private set; }

    /// <summary>Snapshot do preço do serviço (0 = "consultar").</summary>
    public decimal Price { get; private set; }

    /// <summary>Ordem escolhida pelo cliente (0-based).</summary>
    public int SortOrder { get; private set; }

    public Reservation? Reservation { get; private set; }
    public MenuItem? MenuItem { get; private set; }
}

/// <summary>Serviço escolhido para o agendamento, já validado pela Application.</summary>
public record StudioBookingServiceSnapshot(
    Guid ServiceId, string Name, int DurationMinutes, decimal Price);
