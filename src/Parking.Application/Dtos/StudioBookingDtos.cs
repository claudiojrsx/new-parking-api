namespace Parking.Application.Dtos;

// Agenda de verdade do estúdio de beleza: profissionais (com serviços
// que atendem e jornada semanal), bloqueios de agenda e a leitura
// pública da agenda (serviços/profissionais/grade de horários). Só
// beautyStudio; outro tipo na área do dono é 400, no público é 404.
// Campos de entrada anuláveis de propósito: quem valida e monta a
// mensagem 400 { error } em português é o serviço.

/// <summary>
/// Dia da jornada de um profissional — mesmo desenho do horário de
/// funcionamento do local: <paramref name="DayOfWeek"/> 0 = domingo …
/// 6 = sábado; fechado, 24 horas ou personalizado com
/// <paramref name="OpensAt"/>/<paramref name="ClosesAt"/> "HH:mm"
/// (fechar antes de abrir é virada de madrugada).
/// </summary>
public record StudioWorkingHourDto(
    int DayOfWeek,
    string? OpensAt,
    string? ClosesAt,
    bool IsClosed,
    bool Is24Hours);

/// <summary>
/// Profissional do estúdio (área do dono). <paramref name="ServiceIds"/>
/// vazio = atende todos os serviços; <paramref name="WorkingHours"/>
/// vazio = segue o horário de funcionamento do local (preenchido traz
/// os 7 dias). <paramref name="PhotoUrl"/> é null nesta etapa (upload
/// de foto de profissional é etapa futura).
/// </summary>
public record StudioProfessionalResponse(
    Guid Id,
    string Name,
    string? PhotoUrl,
    bool IsActive,
    int SortOrder,
    IReadOnlyList<Guid> ServiceIds,
    IReadOnlyList<StudioWorkingHourDto> WorkingHours);

/// <summary>Lista de profissionais do estúdio ({ items: [...] }), por sortOrder.</summary>
public record StudioProfessionalListResponse(
    IReadOnlyList<StudioProfessionalResponse> Items);

/// <summary>
/// Criar profissional: nome de 2–80 caracteres; isActive omitido assume
/// true; serviceIds omitido/vazio = atende todos (ids precisam ser
/// serviços do próprio local). Teto de 20 por estúdio. Exige Pro.
/// </summary>
public record CreateStudioProfessionalRequest(
    string? Name,
    bool? IsActive = null,
    IReadOnlyList<Guid>? ServiceIds = null);

/// <summary>
/// Editar profissional: nome obrigatório; isActive/serviceIds omitidos
/// preservam o atual (serviceIds [] volta a "atende todos"). Editar/
/// ativar exige Pro; só desativar (sem mudar nome/serviços) é sempre
/// permitido.
/// </summary>
public record UpdateStudioProfessionalRequest(
    string? Name,
    bool? IsActive = null,
    IReadOnlyList<Guid>? ServiceIds = null);

/// <summary>
/// Substituir a jornada semanal do profissional: days [] limpa (volta
/// a seguir o horário do local) ou traz os 7 dias, sem repetir.
/// Exige Pro.
/// </summary>
public record UpdateStudioWorkingHoursRequest(
    IReadOnlyList<StudioWorkingHourDto>? Days);

/// <summary>
/// Bloqueio de agenda (área do dono): professionalId null = estúdio
/// inteiro. professionalName vem para a tela não precisar cruzar
/// listas; null no bloqueio do local todo.
/// </summary>
public record StudioBlockResponse(
    Guid Id,
    Guid? ProfessionalId,
    string? ProfessionalName,
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    string? Reason);

/// <summary>Lista de bloqueios ({ items: [...] }), início mais perto primeiro.</summary>
public record StudioBlockListResponse(
    IReadOnlyList<StudioBlockResponse> Items);

/// <summary>
/// Criar bloqueio: professionalId omitido/null = estúdio inteiro;
/// startsAtUtc/endsAtUtc em ISO 8601 UTC com fim depois do início;
/// reason opcional até 200 caracteres. Exige Pro.
/// </summary>
public record CreateStudioBlockRequest(
    Guid? ProfessionalId,
    DateTime? StartsAtUtc,
    DateTime? EndsAtUtc,
    string? Reason);

/// <summary>Serviço agendável na leitura pública da agenda (só disponíveis).</summary>
public record StudioBookingServiceResponse(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Name,
    string? Description,
    decimal Price,
    int DurationMinutes,
    bool IsFeatured,
    string? PhotoUrl);

/// <summary>Profissional na leitura pública da agenda (só ativos).</summary>
public record StudioBookingProfessionalResponse(
    Guid Id,
    string Name,
    string? PhotoUrl,
    IReadOnlyList<Guid> ServiceIds);

/// <summary>
/// Agenda pública do estúdio
/// (GET /public/parking-lots/{id}/studio-booking, sem login; só
/// estúdio público, senão 404). <paramref name="Enabled"/> só é true
/// quando dá para agendar de verdade: reservas + agenda ligadas, dono
/// Pro/Multi, há serviço disponível, profissional ativo e horário
/// resolvível. Senão <paramref name="UnavailableReason"/> diz o
/// porquê: "disabled" (desligada), "plan" (dono sem Pro),
/// "noServices", "noProfessionals" ou "noHours" (sem horário de
/// funcionamento nem jornada). maxAdvanceDays é a antecedência
/// máxima do agendamento (30).
/// </summary>
public record StudioBookingResponse(
    Guid PlaceId,
    bool Enabled,
    bool AutoConfirm,
    int SlotStepMinutes,
    int MinLeadMinutes,
    int MaxAdvanceDays,
    IReadOnlyList<StudioBookingServiceResponse> Services,
    IReadOnlyList<StudioBookingProfessionalResponse> Professionals,
    string? UnavailableReason);

/// <summary>
/// Um horário livre da grade: início/fim em UTC e o profissional que
/// atenderia (no pedido "qualquer profissional", o livre de menor
/// sortOrder naquele início — um slot por início).
/// </summary>
public record StudioSlotResponse(
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    Guid ProfessionalId,
    string ProfessionalName);

/// <summary>
/// Grade de horários livres de um dia
/// (GET /public/parking-lots/{id}/studio-booking/slots?serviceIds=id1,id2&amp;professionalId=&amp;date=YYYY-MM-DD;
/// serviceId= sozinho continua valendo para cliente antigo).
/// date é o dia local (America/Sao_Paulo) do início do slot;
/// durationMinutes é a duração TOTAL (soma dos serviços) e
/// totalPrice o preço total (0 em algum serviço = "consultar" nele;
/// o total soma o que tem preço). serviceId é o primeiro da lista,
/// para compatibilidade.
/// </summary>
public record StudioSlotsResponse(
    string Date,
    Guid ServiceId,
    int DurationMinutes,
    IReadOnlyList<StudioSlotResponse> Slots,
    IReadOnlyList<Guid>? ServiceIds = null,
    decimal TotalPrice = 0);
