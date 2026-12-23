namespace Parking.Application.Dtos;

/// <summary>
/// Visão pública de um estacionamento (busca do motorista, sem login).
/// Não expõe OwnerId nem dados internos: só o que ajuda a decidir onde parar.
/// </summary>
public record PublicParkingLotResponse(
    Guid Id,
    string Name,
    string Address,
    string? Neighborhood,
    double Latitude,
    double Longitude,
    string? Phone,
    string? WhatsApp,
    /// <summary>Texto livre legado; o horário que vale é o estruturado abaixo.</summary>
    string? OpeningHours,
    string? PhotoUrl,
    /// <summary>Comodidades pelos códigos da API (covered, pix...); vazio = nenhuma.</summary>
    IReadOnlyList<string> Amenities,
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
    /// <summary>Distância em km até o ponto de referência; null quando a busca não informou coordenadas.</summary>
    double? DistanceKm);
