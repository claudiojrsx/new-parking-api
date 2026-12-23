using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Horário de funcionamento de um estacionamento num dia da semana
/// (um registro por dia; a semana completa são 7 registros).
///
/// Três formas, mutuamente exclusivas:
/// - fechado no dia (<see cref="IsClosed"/>);
/// - aberto 24 horas (<see cref="Is24Hours"/>);
/// - horário personalizado (<see cref="OpensAt"/>/<see cref="ClosesAt"/>),
///   inclusive virada de madrugada: abre 18:00 e fecha 02:00 significa
///   fechar às 2h do dia seguinte.
/// </summary>
public class OpeningHour
{
    private OpeningHour() { } // EF Core

    private OpeningHour(Guid parkingLotId, DayOfWeek dayOfWeek,
        TimeOnly? opensAt, TimeOnly? closesAt, bool isClosed, bool is24Hours)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        DayOfWeek = dayOfWeek;
        OpensAt = opensAt;
        ClosesAt = closesAt;
        IsClosed = isClosed;
        Is24Hours = is24Hours;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public DayOfWeek DayOfWeek { get; private set; }
    public TimeOnly? OpensAt { get; private set; }
    public TimeOnly? ClosesAt { get; private set; }
    public bool IsClosed { get; private set; }
    public bool Is24Hours { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public static OpeningHour Create(Guid parkingLotId, DayOfWeek dayOfWeek,
        TimeOnly? opensAt, TimeOnly? closesAt, bool isClosed, bool is24Hours)
    {
        Validate(dayOfWeek, opensAt, closesAt, isClosed, is24Hours);
        return new OpeningHour(parkingLotId, dayOfWeek, opensAt, closesAt, isClosed, is24Hours);
    }

    /// <summary>Atualiza o horário deste dia no lugar (sem trocar o registro).</summary>
    public void Update(TimeOnly? opensAt, TimeOnly? closesAt, bool isClosed, bool is24Hours)
    {
        Validate(DayOfWeek, opensAt, closesAt, isClosed, is24Hours);
        OpensAt = opensAt;
        ClosesAt = closesAt;
        IsClosed = isClosed;
        Is24Hours = is24Hours;
    }

    private static void Validate(DayOfWeek dayOfWeek,
        TimeOnly? opensAt, TimeOnly? closesAt, bool isClosed, bool is24Hours)
    {
        var day = DayName(dayOfWeek);

        if (isClosed && is24Hours)
            throw new DomainException(
                $"Horário de {day}: não pode estar fechado e aberto 24 horas ao mesmo tempo.");

        if (isClosed && (opensAt is not null || closesAt is not null))
            throw new DomainException(
                $"Horário de {day}: dia fechado não tem horário de abertura/fechamento.");

        if (is24Hours && (opensAt is not null || closesAt is not null))
            throw new DomainException(
                $"Horário de {day}: aberto 24 horas não tem horário de abertura/fechamento.");

        if (!isClosed && !is24Hours)
        {
            if (opensAt is null || closesAt is null)
                throw new DomainException(
                    $"Horário de {day}: informe o horário de abertura e o de fechamento, " +
                    "ou marque fechado/24 horas.");

            // Fechar antes de abrir é virada de madrugada (válido); fechar
            // exatamente na abertura não faz sentido — para isso existe o 24 horas.
            if (opensAt == closesAt)
                throw new DomainException(
                    $"Horário de {day}: abertura e fechamento iguais não valem; " +
                    "se funciona o dia todo, marque 24 horas.");
        }
    }

    /// <summary>Nome do dia em português, para mensagens de validação.</summary>
    public static string DayName(DayOfWeek dayOfWeek) => dayOfWeek switch
    {
        DayOfWeek.Sunday => "domingo",
        DayOfWeek.Monday => "segunda-feira",
        DayOfWeek.Tuesday => "terça-feira",
        DayOfWeek.Wednesday => "quarta-feira",
        DayOfWeek.Thursday => "quinta-feira",
        DayOfWeek.Friday => "sexta-feira",
        DayOfWeek.Saturday => "sábado",
        _ => "dia da semana"
    };
}
