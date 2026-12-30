using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Profissional de um estúdio de beleza (agenda de verdade): quem
/// atende os serviços agendáveis. Teto de
/// <see cref="MaxProfessionalsPerLot"/> por local (regra da
/// Application, que conta os existentes). <see cref="PhotoUrl"/>
/// existe no modelo/contrato, mas upload de foto de profissional é
/// etapa futura — nesta etapa nasce null e nenhuma rota o preenche.
/// <see cref="IsActive"/> false = fora da agenda pública (agendamentos
/// já feitos continuam valendo e o histórico fica). A ordem de
/// exibição/desempate ("qualquer profissional") é o
/// <see cref="SortOrder"/> (0 = primeiro, sem buracos).
/// </summary>
public class StudioProfessional
{
    public const int MinNameLength = 2;
    public const int MaxNameLength = 80;
    public const int MaxProfessionalsPerLot = 20;

    private StudioProfessional() { } // EF Core

    private StudioProfessional(Guid parkingLotId, string name, bool isActive,
        int sortOrder, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Name = name;
        IsActive = isActive;
        SortOrder = sortOrder;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Foto do profissional; null nesta etapa (upload é etapa futura).</summary>
    public string? PhotoUrl { get; private set; }

    /// <summary>false = desativado: some da agenda pública, histórico fica.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Posição na lista do estúdio (0 = primeiro). Sem buracos.</summary>
    public int SortOrder { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    /// <summary>
    /// Serviços que atende (join). Lista VAZIA = atende todos os
    /// serviços do estúdio — é o padrão de quem não restringiu nada.
    /// </summary>
    public ICollection<StudioProfessionalService> Services { get; private set; } =
        new List<StudioProfessionalService>();

    /// <summary>
    /// Jornada semanal própria (0 ou 7 registros, um por dia). Vazia =
    /// segue o horário de funcionamento do local.
    /// </summary>
    public ICollection<StudioProfessionalWorkingHour> WorkingHours { get; private set; } =
        new List<StudioProfessionalWorkingHour>();

    public static StudioProfessional Create(Guid parkingLotId, string? name,
        bool isActive, int sortOrder, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (sortOrder < 0)
            throw new DomainException("Ordem do profissional não pode ser negativa.");
        return new StudioProfessional(parkingLotId, ValidateName(name), isActive,
            sortOrder, DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    /// <summary>Edita nome/ativo (serviços e jornada são métodos/rotas próprios).</summary>
    public void Update(string? name, bool isActive, DateTime nowUtc)
    {
        Name = ValidateName(name);
        IsActive = isActive;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    public void SetSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
            throw new DomainException("Ordem do profissional não pode ser negativa.");
        SortOrder = sortOrder;
    }

    /// <summary>Nome do profissional: 2–80 caracteres depois de aparar.</summary>
    public static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < MinNameLength or > MaxNameLength)
            throw new DomainException(
                $"Nome do profissional deve ter de {MinNameLength} a " +
                $"{MaxNameLength} caracteres.");
        return trimmed;
    }
}

/// <summary>
/// Join profissional ↔ serviço que ele atende. Sem linhas para um
/// profissional = atende todos. FK do profissional em cascata; FK do
/// serviço Restrict de propósito (local → profissional → join e
/// local → categoria → serviço → join seriam multiple cascade paths,
/// que o SQL Server recusa) — excluir serviço/categoria limpa os
/// joins antes, na Application.
/// </summary>
public class StudioProfessionalService
{
    private StudioProfessionalService() { } // EF Core

    public StudioProfessionalService(Guid professionalId, Guid menuItemId)
    {
        if (professionalId == Guid.Empty)
            throw new DomainException("Profissional é obrigatório.");
        if (menuItemId == Guid.Empty)
            throw new DomainException("Serviço é obrigatório.");
        ProfessionalId = professionalId;
        MenuItemId = menuItemId;
    }

    public Guid ProfessionalId { get; private set; }

    /// <summary>Serviço (MenuItem do estúdio) que o profissional atende.</summary>
    public Guid MenuItemId { get; private set; }

    public StudioProfessional? Professional { get; private set; }
    public MenuItem? MenuItem { get; private set; }
}

/// <summary>
/// Jornada de um profissional num dia da semana — mesmo desenho do
/// <see cref="OpeningHour"/> do local: fechado, 24 horas ou
/// personalizado com virada de madrugada (abre 18:00, fecha 02:00 =
/// fecha às 2h do dia seguinte). A semana completa são 7 registros;
/// nenhum registro = segue o horário do local. A grade de horários é
/// a interseção funcionamento do local ∩ jornada do profissional.
/// </summary>
public class StudioProfessionalWorkingHour
{
    private StudioProfessionalWorkingHour() { } // EF Core

    private StudioProfessionalWorkingHour(Guid professionalId, DayOfWeek dayOfWeek,
        TimeOnly? opensAt, TimeOnly? closesAt, bool isClosed, bool is24Hours)
    {
        Id = Guid.NewGuid();
        ProfessionalId = professionalId;
        DayOfWeek = dayOfWeek;
        OpensAt = opensAt;
        ClosesAt = closesAt;
        IsClosed = isClosed;
        Is24Hours = is24Hours;
    }

    public Guid Id { get; private set; }
    public Guid ProfessionalId { get; private set; }
    public DayOfWeek DayOfWeek { get; private set; }
    public TimeOnly? OpensAt { get; private set; }
    public TimeOnly? ClosesAt { get; private set; }
    public bool IsClosed { get; private set; }
    public bool Is24Hours { get; private set; }

    public StudioProfessional? Professional { get; private set; }

    public static StudioProfessionalWorkingHour Create(Guid professionalId,
        DayOfWeek dayOfWeek, TimeOnly? opensAt, TimeOnly? closesAt,
        bool isClosed, bool is24Hours)
    {
        if (professionalId == Guid.Empty)
            throw new DomainException("Profissional é obrigatório.");
        Validate(dayOfWeek, opensAt, closesAt, isClosed, is24Hours);
        return new StudioProfessionalWorkingHour(professionalId, dayOfWeek,
            opensAt, closesAt, isClosed, is24Hours);
    }

    /// <summary>Atualiza o dia no lugar (sem trocar o registro).</summary>
    public void Update(TimeOnly? opensAt, TimeOnly? closesAt, bool isClosed,
        bool is24Hours)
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
        var day = OpeningHour.DayName(dayOfWeek);

        if (isClosed && is24Hours)
            throw new DomainException(
                $"Jornada de {day}: não pode estar fechado e aberto 24 horas ao mesmo tempo.");

        if (isClosed && (opensAt is not null || closesAt is not null))
            throw new DomainException(
                $"Jornada de {day}: dia fechado não tem horário de início/fim.");

        if (is24Hours && (opensAt is not null || closesAt is not null))
            throw new DomainException(
                $"Jornada de {day}: aberto 24 horas não tem horário de início/fim.");

        if (!isClosed && !is24Hours)
        {
            if (opensAt is null || closesAt is null)
                throw new DomainException(
                    $"Jornada de {day}: informe o horário de início e o de fim, " +
                    "ou marque fechado/24 horas.");

            if (opensAt == closesAt)
                throw new DomainException(
                    $"Jornada de {day}: início e fim iguais não valem; " +
                    "se atende o dia todo, marque 24 horas.");
        }
    }
}

/// <summary>
/// Bloqueio de agenda do estúdio (folga, feriado, manutenção):
/// intervalo UTC [StartsAtUtc, EndsAtUtc) em que não se agenda.
/// <see cref="ProfessionalId"/> null = bloqueia o local inteiro;
/// preenchido = só aquele profissional. Bloqueio não cancela
/// agendamento já feito — só impede horário novo sobreposto.
/// Teto de <see cref="MaxBlocksPerLot"/> por local (regra da
/// Application), para a lista não virar depósito.
/// </summary>
public class StudioTimeBlock
{
    public const int MaxReasonLength = 200;
    public const int MaxBlocksPerLot = 200;

    private StudioTimeBlock() { } // EF Core

    private StudioTimeBlock(Guid parkingLotId, Guid? professionalId,
        DateTime startsAtUtc, DateTime endsAtUtc, string? reason, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        ProfessionalId = professionalId;
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
        Reason = reason;
        CreatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }

    /// <summary>Profissional bloqueado; null = estúdio inteiro.</summary>
    public Guid? ProfessionalId { get; private set; }

    public DateTime StartsAtUtc { get; private set; }
    public DateTime EndsAtUtc { get; private set; }

    /// <summary>Motivo opcional (ex.: "Folga", "Feriado"), até 200 caracteres.</summary>
    public string? Reason { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }
    public StudioProfessional? Professional { get; private set; }

    public static StudioTimeBlock Create(Guid parkingLotId, Guid? professionalId,
        DateTime startsAtUtc, DateTime endsAtUtc, string? reason, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        var starts = AsUtc(startsAtUtc);
        var ends = AsUtc(endsAtUtc);
        if (ends <= starts)
            throw new DomainException(
                "O bloqueio deve terminar depois de começar " +
                "(endsAtUtc maior que startsAtUtc).");
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is { Length: > MaxReasonLength })
            throw new DomainException(
                $"O motivo do bloqueio deve ter no máximo {MaxReasonLength} caracteres.");
        return new StudioTimeBlock(parkingLotId,
            professionalId == Guid.Empty ? null : professionalId,
            starts, ends, trimmedReason, AsUtc(nowUtc));
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
