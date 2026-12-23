using System.ComponentModel.DataAnnotations;

namespace Parking.Application.Dtos;

public record PriceTableRequest(
    [Range(0, 100000)] decimal FirstHour,
    [Range(0, 100000)] decimal AdditionalHour,
    [Range(0, 100000)] decimal? DailyRate,
    [Range(0, 100000)] decimal? MonthlyRate);

/// <summary>
/// Horário de um dia da semana. <paramref name="DayOfWeek"/> segue o enum do
/// .NET (0 = domingo … 6 = sábado). Três formas exclusivas: fechado
/// (<paramref name="IsClosed"/>), 24 horas (<paramref name="Is24Hours"/>) ou
/// personalizado com <paramref name="OpensAt"/>/<paramref name="ClosesAt"/>
/// no formato "HH:mm" — fechar antes de abrir é virada de madrugada
/// (ex.: abre 18:00, fecha 02:00).
/// </summary>
public record OpeningHourRequest(
    [Range(0, 6)] int DayOfWeek,
    string? OpensAt,
    string? ClosesAt,
    bool IsClosed,
    bool Is24Hours);

/// <summary>Horário de um dia da semana, como devolvido nas respostas.</summary>
public record OpeningHourResponse(
    int DayOfWeek,
    string? OpensAt,
    string? ClosesAt,
    bool IsClosed,
    bool Is24Hours);

/// <summary>Payload de criação e de edição (PUT) de um estacionamento.</summary>
public record UpsertParkingLotRequest(
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, StringLength(250)] string Address,
    [StringLength(80)] string? Neighborhood,
    [Range(-90, 90)] double Latitude,
    [Range(-180, 180)] double Longitude,
    [StringLength(20)] string? Phone,
    [StringLength(20)] string? WhatsApp,
    /// <summary>
    /// Texto livre legado (ex.: "Seg a sáb, 7h às 22h"). Não alimenta o
    /// "aberto agora" — quem manda é <paramref name="WeeklyHours"/>. Na
    /// edição, omitir/null preserva o texto atual.
    /// </summary>
    [StringLength(120)] string? OpeningHours,
    /// <summary>
    /// Horário estruturado da semana: null = não mexe (na criação, sem
    /// horário); lista vazia = remove o horário; lista com os 7 dias =
    /// substitui a semana inteira.
    /// </summary>
    List<OpeningHourRequest>? WeeklyHours,
    /// <summary>
    /// Comodidades pelos códigos da API: covered, cameras, valet,
    /// motorcycles, evCharging, accessible, pix, creditCard. Na criação,
    /// null/vazio = nenhuma. Na edição, null = não mexe; lista vazia limpa;
    /// lista preenchida substitui o conjunto. Código desconhecido é 400.
    /// </summary>
    List<string>? Amenities,
    [Required] PriceTableRequest PriceTable,
    [Range(0, 100000)] int TotalSpots,
    /// <summary>Se não informado na criação, assume o total de vagas.</summary>
    [Range(0, 100000)] int? AvailableSpots);

public record UpdateAvailabilityRequest([Range(0, 100000)] int AvailableSpots);

public record PriceTableResponse(decimal FirstHour, decimal AdditionalHour, decimal? DailyRate, decimal? MonthlyRate);

public record AvailabilityResponse(int TotalSpots, int AvailableSpots, DateTime UpdatedAt);

public record ParkingLotResponse(
    Guid Id,
    Guid OwnerId,
    string Name,
    string Address,
    string? Neighborhood,
    double Latitude,
    double Longitude,
    string? Phone,
    string? WhatsApp,
    string? OpeningHours,
    string? PhotoUrl,
    /// <summary>Comodidades pelos códigos da API (covered, pix...); vazio = nenhuma.</summary>
    IReadOnlyList<string> Amenities,
    bool IsActive,
    PriceTableResponse PriceTable,
    AvailabilityResponse Availability,
    /// <summary>Horário estruturado (segunda a domingo); vazio = não informado.</summary>
    IReadOnlyList<OpeningHourResponse> WeeklyHours,
    /// <summary>Aberto agora (fuso America/Sao_Paulo); null = horário não informado.</summary>
    bool? IsOpenNow,
    /// <summary>Ex.: "Aberto agora · fecha às 22:00", "Fechado · abre amanhã às 08:00".</summary>
    string? OpeningStatusLabel,
    /// <summary>Horário de hoje: "08:00–22:00", "24 horas" ou "Fechado".</summary>
    string? TodayHoursLabel,
    DateTime CreatedAt,
    DateTime UpdatedAt);
