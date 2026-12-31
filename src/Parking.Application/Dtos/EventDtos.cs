namespace Parking.Application.Dtos;

// Agenda de eventos e happy hour do local (qualquer tipo: estacionamento,
// quiosque ou bar). Categorias: "liveMusic" (música ao vivo), "happyHour",
// "feijoada", "sportsTv" (esporte na TV), "party" (festa), "promotion"
// (promoção) e "other" (outro). Recorrência: "none" = evento único numa
// data; "weekly" = toda semana no mesmo dia.

/// <summary>
/// Evento da agenda na área do dono (ativo ou pausado). A lista do dono
/// vem ordenada: ativos primeiro; dentro de cada grupo, semanais por
/// weekday/horário e depois únicos por data/horário (empate por título).
/// <paramref name="EventDate"/> ("yyyy-MM-dd") só no único;
/// <paramref name="Weekday"/> (0 = domingo … 6 = sábado) só no semanal.
/// <paramref name="StartTime"/>/<paramref name="EndTime"/> são "HH:mm"
/// (hora local); fim antes do início = virada de madrugada
/// (<paramref name="CrossesMidnight"/> true).
/// </summary>
public record PlaceEventResponse(
    Guid Id,
    Guid ParkingLotId,
    string Title,
    /// <summary>"liveMusic" | "happyHour" | "feijoada" | "sportsTv" | "party" | "promotion" | "other".</summary>
    string Category,
    string? Description,
    /// <summary>"none" (único) ou "weekly" (toda semana).</summary>
    string Recurrence,
    /// <summary>Data do evento único ("yyyy-MM-dd"); null no semanal.</summary>
    string? EventDate,
    /// <summary>Dia da semana do semanal (0 = domingo … 6 = sábado); null no único.</summary>
    int? Weekday,
    /// <summary>Início "HH:mm" (hora local America/Sao_Paulo).</summary>
    string StartTime,
    /// <summary>Fim "HH:mm"; antes do início = termina de madrugada.</summary>
    string EndTime,
    bool CrossesMidnight,
    /// <summary>false = pausado (fora da agenda pública).</summary>
    bool IsActive,
    /// <summary>Banner opcional do evento (URL pública); null = sem banner.</summary>
    string? ImageUrl,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// Criar/editar evento da agenda (POST/PUT). Título de 2 a 120
/// caracteres; descrição opcional até 500 (vazia/null limpa na edição).
/// category: "liveMusic", "happyHour", "feijoada", "sportsTv", "party",
/// "promotion" ou "other". recurrence: "none" (único — eventDate
/// "yyyy-MM-dd" obrigatória, weekday é ignorado/normalizado para null)
/// ou "weekly" (toda semana — weekday 0–6 obrigatório, 0 = domingo,
/// eventDate é ignorado/normalizado para null). startTime/endTime
/// "HH:mm"; endTime antes de startTime é virada de madrugada; iguais é
/// 400. isActive omitido: na criação assume true, na edição preserva o
/// estado atual. Evento único com data no passado é aceito (não aparece
/// na agenda pública) para o dono poder corrigir a data sem travar.
/// Máximo de 30 eventos por local (ativos + pausados).
/// </summary>
public record UpsertPlaceEventRequest(
    string? Title,
    string? Category,
    string? Description,
    string? Recurrence,
    string? EventDate,
    int? Weekday,
    string? StartTime,
    string? EndTime,
    bool? IsActive);

/// <summary>
/// Uma ocorrência concreta da agenda pública (o evento semanal vira uma
/// ocorrência por semana dentro da janela). <paramref name="Date"/> é o
/// dia em que a ocorrência COMEÇA ("yyyy-MM-dd", fuso
/// America/Sao_Paulo) — ocorrência de ontem que virou a madrugada e
/// ainda está rolando entra com a data de ontem, isToday true e
/// isOngoing true.
/// </summary>
public record EventOccurrenceResponse(
    Guid EventId,
    string Title,
    string Category,
    string? Description,
    /// <summary>Dia de início da ocorrência ("yyyy-MM-dd", America/Sao_Paulo).</summary>
    string Date,
    string StartTime,
    string EndTime,
    bool CrossesMidnight,
    /// <summary>Começa hoje — ou começou ontem e ainda está rolando (virada).</summary>
    bool IsToday,
    /// <summary>Está rolando agora (início inclusivo, fim exclusivo).</summary>
    bool IsOngoing,
    /// <summary>Banner opcional do evento (URL pública); null = sem banner.</summary>
    string? ImageUrl);

/// <summary>
/// Agenda pública do local: ocorrências dos eventos ativos com início de
/// ontem (só a que ainda está rolando por virada de madrugada) até
/// hoje + 13 dias — 14 dias a partir de hoje, fuso America/Sao_Paulo —
/// ordenadas por data/hora de início.
/// </summary>
public record PublicPlaceEventsResponse(
    IReadOnlyList<EventOccurrenceResponse> Items);

/// <summary>
/// Evento de hoje no DTO público do local (busca/detalhe/by-ids): o
/// primeiro de hoje por horário — se houver um de ontem ainda rolando
/// (virada de madrugada), ele vem primeiro, com isOngoing true. É o
/// sinal do selo "Hoje: ..." no card; null = nada hoje.
/// </summary>
public record TodayEventResponse(
    Guid EventId,
    string Title,
    string Category,
    string StartTime,
    string EndTime,
    bool CrossesMidnight,
    bool IsOngoing,
    /// <summary>Banner opcional do evento (URL pública) p/ miniatura do selo; null = sem banner.</summary>
    string? ImageUrl);
