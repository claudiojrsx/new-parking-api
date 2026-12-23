using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>Disponibilidade de vagas de um estacionamento (1 para 1), atualizada manualmente pelo dono.</summary>
public class Availability
{
    private Availability() { } // EF Core

    private Availability(Guid parkingLotId, int totalSpots, int availableSpots)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        TotalSpots = totalSpots;
        AvailableSpots = availableSpots;
        UpdatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public int TotalSpots { get; private set; }
    public int AvailableSpots { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public static Availability Create(Guid parkingLotId, int totalSpots, int availableSpots)
    {
        Validate(totalSpots, availableSpots);
        return new Availability(parkingLotId, totalSpots, availableSpots);
    }

    public void UpdateAvailableSpots(int availableSpots)
    {
        Validate(TotalSpots, availableSpots);
        AvailableSpots = availableSpots;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Altera o total de vagas; se o total ficar abaixo das vagas livres, ajusta as livres.</summary>
    public void UpdateTotalSpots(int totalSpots)
    {
        if (totalSpots < 0)
            throw new DomainException("Total de vagas não pode ser negativo.");

        TotalSpots = totalSpots;
        if (AvailableSpots > TotalSpots)
            AvailableSpots = TotalSpots;
        UpdatedAt = DateTime.UtcNow;
    }

    private static void Validate(int totalSpots, int availableSpots)
    {
        if (totalSpots < 0)
            throw new DomainException("Total de vagas não pode ser negativo.");
        if (availableSpots < 0 || availableSpots > totalSpots)
            throw new DomainException("Vagas livres devem estar entre 0 e o total de vagas.");
    }
}
