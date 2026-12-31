using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Categoria de um evento da agenda do local. Os códigos da API
/// ("liveMusic", "happyHour" etc.) são mapeados na Application e a
/// coluna grava o mesmo texto (configuração na Infrastructure), como o
/// tipo da câmera.
/// </summary>
public enum PlaceEventCategory
{
    /// <summary>Música ao vivo ("liveMusic").</summary>
    LiveMusic = 1,
    /// <summary>Happy hour ("happyHour").</summary>
    HappyHour = 2,
    /// <summary>Feijoada ("feijoada").</summary>
    Feijoada = 3,
    /// <summary>Esporte na TV ("sportsTv").</summary>
    SportsTv = 4,
    /// <summary>Festa ("party").</summary>
    Party = 5,
    /// <summary>Promoção ("promotion").</summary>
    Promotion = 6,
    /// <summary>Outro ("other").</summary>
    Other = 7,
}

/// <summary>
/// Recorrência do evento: único numa data ("none") ou toda semana no
/// mesmo dia ("weekly"). A coluna grava o código de texto da API.
/// </summary>
public enum PlaceEventRecurrence
{
    /// <summary>Evento único: vale <see cref="PlaceEvent.EventDate"/>.</summary>
    None = 1,
    /// <summary>Toda semana: vale <see cref="PlaceEvent.Weekday"/>.</summary>
    Weekly = 2,
}

/// <summary>
/// Evento da agenda de um local (estacionamento, quiosque ou bar —
/// qualquer tipo): happy hour de sexta, música ao vivo no sábado,
/// feijoada, jogo na TV, festa numa data... O dono cadastra até 30 por
/// local (teto da Application) e o público vê as próximas ocorrências
/// (janela de 14 dias calculada na Application, fuso America/Sao_Paulo).
///
/// Duas formas, mutuamente exclusivas:
/// - único (<see cref="PlaceEventRecurrence.None"/>): <see cref="EventDate"/>
///   obrigatória e <see cref="Weekday"/> null;
/// - semanal (<see cref="PlaceEventRecurrence.Weekly"/>): <see cref="Weekday"/>
///   obrigatório (0 = domingo … 6 = sábado, enum DayOfWeek do .NET) e
///   <see cref="EventDate"/> null.
///
/// Horário local de parede (<see cref="StartTime"/>/<see cref="EndTime"/>,
/// sem fuso gravado — a leitura pública interpreta em America/Sao_Paulo).
/// Fim antes do início é virada de madrugada (ex.: 22:00–02:00 termina no
/// dia seguinte); fim igual ao início não é evento válido.
/// <see cref="IsActive"/> false = pausado pelo dono (some do público, não
/// gera aviso; reativar volta a aparecer e avisa quem favoritou, com
/// dedupe). Evento único no passado pode existir (o dono corrige a data
/// depois) — só não aparece na agenda pública. Excluir o local (FK)
/// exclui os eventos em cascata.
/// </summary>
public class PlaceEvent
{
    private PlaceEvent() { } // EF Core

    private PlaceEvent(Guid parkingLotId, string title, PlaceEventCategory category,
        string? description, PlaceEventRecurrence recurrence, DateOnly? eventDate,
        DayOfWeek? weekday, TimeOnly startTime, TimeOnly endTime, bool isActive,
        DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Title = title;
        Category = category;
        Description = description;
        Recurrence = recurrence;
        EventDate = eventDate;
        Weekday = weekday;
        StartTime = startTime;
        EndTime = endTime;
        IsActive = isActive;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>Título do evento (2–120 caracteres), ex.: "Samba ao vivo".</summary>
    public string Title { get; private set; } = string.Empty;
    public PlaceEventCategory Category { get; private set; }
    /// <summary>Detalhes opcionais (até 500 caracteres); null = sem descrição.</summary>
    public string? Description { get; private set; }
    public PlaceEventRecurrence Recurrence { get; private set; }
    /// <summary>Data do evento único; null no semanal.</summary>
    public DateOnly? EventDate { get; private set; }
    /// <summary>Dia da semana do evento semanal; null no único.</summary>
    public DayOfWeek? Weekday { get; private set; }
    /// <summary>Início (hora local de parede, America/Sao_Paulo na leitura).</summary>
    public TimeOnly StartTime { get; private set; }
    /// <summary>Fim; antes do início = termina de madrugada, no dia seguinte.</summary>
    public TimeOnly EndTime { get; private set; }
    /// <summary>false = pausado pelo dono (fora do público).</summary>
    public bool IsActive { get; private set; }
    /// <summary>
    /// Banner opcional do evento (URL pública do storage — relativa
    /// /uploads/events/... no Local, absoluta do bucket no S3/R2, mesmo
    /// padrão das fotos de local e do avatar). Null = sem banner (o
    /// público vê o card como sempre). É a arte da promoção/festa que o
    /// dono sobe no editor de eventos; aparece no card da agenda
    /// pública do detalhe e como miniatura do selo "Hoje" na busca.
    /// </summary>
    public string? ImageUrl { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    /// <summary>true quando o evento vira a madrugada (fim antes do início).</summary>
    public bool CrossesMidnight => EndTime < StartTime;

    public const int MinTitleLength = 2;
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 500;

    public static PlaceEvent Create(Guid parkingLotId, string title,
        PlaceEventCategory category, string? description,
        PlaceEventRecurrence recurrence, DateOnly? eventDate, DayOfWeek? weekday,
        TimeOnly startTime, TimeOnly endTime, bool isActive, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        Validate(title, category, description, recurrence, eventDate, weekday,
            startTime, endTime);
        return new PlaceEvent(parkingLotId, title.Trim(), category,
            TrimOrNull(description), recurrence, eventDate, weekday,
            startTime, endTime, isActive,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    /// <summary>Edição completa pelo dono (PUT): substitui os campos do evento.</summary>
    public void Update(string title, PlaceEventCategory category, string? description,
        PlaceEventRecurrence recurrence, DateOnly? eventDate, DayOfWeek? weekday,
        TimeOnly startTime, TimeOnly endTime, bool isActive, DateTime nowUtc)
    {
        Validate(title, category, description, recurrence, eventDate, weekday,
            startTime, endTime);
        Title = title.Trim();
        Category = category;
        Description = TrimOrNull(description);
        Recurrence = recurrence;
        EventDate = eventDate;
        Weekday = weekday;
        StartTime = startTime;
        EndTime = endTime;
        IsActive = isActive;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Define/troca o banner do evento (URL já salva no storage).</summary>
    public void SetImage(string imageUrl, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
            throw new DomainException("Banner do evento é obrigatório.");
        ImageUrl = imageUrl.Trim();
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Remove o banner do evento (volta a null). Idempotente.</summary>
    public void ClearImage(DateTime nowUtc)
    {
        ImageUrl = null;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    private static void Validate(string? title, PlaceEventCategory category,
        string? description, PlaceEventRecurrence recurrence, DateOnly? eventDate,
        DayOfWeek? weekday, TimeOnly startTime, TimeOnly endTime)
    {
        var trimmedTitle = title?.Trim() ?? string.Empty;
        if (trimmedTitle.Length is < MinTitleLength or > MaxTitleLength)
            throw new DomainException(
                $"Título do evento deve ter de {MinTitleLength} a {MaxTitleLength} caracteres.");
        if (!Enum.IsDefined(category))
            throw new DomainException("Categoria do evento inválida.");
        if (description?.Trim() is { Length: > MaxDescriptionLength })
            throw new DomainException(
                $"Descrição do evento deve ter no máximo {MaxDescriptionLength} caracteres.");
        if (!Enum.IsDefined(recurrence))
            throw new DomainException("Recorrência do evento inválida.");
        if (recurrence == PlaceEventRecurrence.None)
        {
            if (eventDate is null)
                throw new DomainException(
                    "Evento único precisa da data (eventDate).");
            if (weekday is not null)
                throw new DomainException(
                    "Evento único não tem dia da semana (weekday).");
        }
        else
        {
            if (weekday is null || !Enum.IsDefined(weekday.Value))
                throw new DomainException(
                    "Evento semanal precisa do dia da semana (weekday de 0 a 6).");
            if (eventDate is not null)
                throw new DomainException(
                    "Evento semanal não tem data única (eventDate).");
        }
        if (endTime == startTime)
            throw new DomainException(
                "O horário de fim não pode ser igual ao de início.");
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
