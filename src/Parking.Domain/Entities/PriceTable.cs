using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>Tabela de preços de um estacionamento (1 para 1).</summary>
public class PriceTable
{
    private PriceTable() { } // EF Core

    private PriceTable(Guid parkingLotId, decimal firstHour, decimal additionalHour,
        decimal? dailyRate, decimal? monthlyRate)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        FirstHour = firstHour;
        AdditionalHour = additionalHour;
        DailyRate = dailyRate;
        MonthlyRate = monthlyRate;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public decimal FirstHour { get; private set; }
    public decimal AdditionalHour { get; private set; }
    public decimal? DailyRate { get; private set; }
    public decimal? MonthlyRate { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public static PriceTable Create(Guid parkingLotId, decimal firstHour, decimal additionalHour,
        decimal? dailyRate, decimal? monthlyRate)
    {
        Validate(firstHour, additionalHour, dailyRate, monthlyRate);
        return new PriceTable(parkingLotId, firstHour, additionalHour, dailyRate, monthlyRate);
    }

    public void Update(decimal firstHour, decimal additionalHour, decimal? dailyRate, decimal? monthlyRate)
    {
        Validate(firstHour, additionalHour, dailyRate, monthlyRate);
        FirstHour = firstHour;
        AdditionalHour = additionalHour;
        DailyRate = dailyRate;
        MonthlyRate = monthlyRate;
    }

    private static void Validate(decimal firstHour, decimal additionalHour, decimal? dailyRate, decimal? monthlyRate)
    {
        if (firstHour < 0 || additionalHour < 0 || dailyRate < 0 || monthlyRate < 0)
            throw new DomainException("Preços não podem ser negativos.");
    }
}
