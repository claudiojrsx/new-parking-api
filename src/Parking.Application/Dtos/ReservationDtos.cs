namespace Parking.Application.Dtos;

// Reserva de mesa e vaga: o visitante logado pede (POST
// /public/parking-lots/{id}/reservations), o dono confirma/recusa na
// área dele (/parking-lots/{id}/reservations) e o visitante acompanha
// em /me/reservations. Sem pagamento/sinal/multa nesta versão. Os
// campos de entrada são anuláveis de propósito: quem valida e monta a
// mensagem 400 { error } em português é o serviço, não o model binding.

/// <summary>
/// Pedir uma reserva (POST /public/parking-lots/{id}/reservations,
/// exige login — anônimo é 401). <paramref name="StartsAtUtc"/> é o
/// início em ISO 8601 UTC, no futuro e em até 30 dias;
/// <paramref name="DurationMinutes"/> é 60, 120, 180 ou 240;
/// <paramref name="PartySize"/> é o tamanho do grupo (1–20) — no
/// estacionamento consome esse tanto de vagas da capacidade, no
/// os demais tipos consomem 1 mesa/horário; <paramref name="Phone"/> opcional
/// (8–20 caracteres: dígitos, espaços e +()-);
/// <paramref name="Note"/> opcional até 300 caracteres. Se o local tem
/// horário de funcionamento cadastrado, o intervalo inteiro precisa
/// caber nele. Nasce "pending", aguardando o dono.
///
/// Agendamento de estúdio de beleza (agenda de verdade): com
/// <paramref name="ServiceId"/> ou <paramref name="ServiceIds"/>
/// presente, o pedido vira agendamento. Vários serviços no mesmo
/// atendimento (corte + barba): serviceIds traz 1..10 ids, a duração
/// é a SOMA das durações e o preço é o total (durationMinutes/
/// partySize do pedido são ignorados; partySize gravado é 1); o
/// profissional precisa atender TODOS os serviços escolhidos.
/// serviceId sozinho continua valendo (cliente antigo); se os dois
/// vierem, serviceIds manda e serviceId precisa estar na lista.
/// <paramref name="ProfessionalId"/> opcional escolhe o profissional
/// (omitido = qualquer um livre que atenda todos) e o status nasce
/// "confirmed" se o estúdio confirma automaticamente, senão
/// "pending". Estúdio com a agenda ligada e SEM serviço é 400
/// pedindo para escolher o serviço (não cai na reserva genérica).
/// </summary>
public record CreateReservationRequest(
    DateTime? StartsAtUtc,
    int? DurationMinutes,
    int? PartySize,
    string? Phone,
    string? Note,
    Guid? ServiceId = null,
    Guid? ProfessionalId = null,
    IReadOnlyList<Guid>? ServiceIds = null);

/// <summary>
/// Um serviço do agendamento de estúdio, com snapshot do ato da
/// reserva (nome/duração/preço não mudam se o serviço for editado ou
/// excluído depois; serviceId vira null na exclusão).
/// </summary>
public record ReservationServiceResponse(
    Guid? ServiceId,
    string Name,
    int DurationMinutes,
    decimal Price);

/// <summary>
/// Uma reserva, na visão do visitante (criação, /me/reservations,
/// cancelamento) e do dono (lista e ações em
/// /parking-lots/{id}/reservations). <paramref name="Status"/> é
/// "pending", "confirmed", "rejected", "cancelled", "completed",
/// "noShow" ou "expired"; <paramref name="StatusReason"/> traz o
/// motivo da recusa (obrigatório) ou do cancelamento pelo dono
/// (opcional). <paramref name="VisitorEmail"/> só vem na visão do
/// dono — na do visitante é null (o e-mail dela não precisa voltar).
/// Os campos de estúdio só vêm em agendamento de estúdio de beleza;
/// na reserva genérica são null e <paramref name="Services"/> vem
/// vazio. Com vários serviços, serviceId é o primeiro, serviceName
/// traz os nomes unidos com " + ", serviceDurationMinutes e
/// servicePrice são os TOTAIS, e <paramref name="Services"/> lista
/// cada serviço com seu snapshot, na ordem escolhida. Snapshot não
/// muda se o serviço/profissional for editado ou excluído depois
/// (o id vira null na exclusão, o snapshot fica).
/// <paramref name="CustomerAvatarUrl"/> é a foto de perfil do cliente
/// (null = sem foto) — vem na visão do dono (lista do local, central
/// de reservas recebidas e ações) e na do próprio visitante.
/// </summary>
public record ReservationResponse(
    Guid Id,
    Guid PlaceId,
    string PlaceName,
    /// <summary>Tipo do local: "parking", "beachKiosk", "bar", "pizzeria", "cafe", "beautyStudio", "iceCreamShop", "bakery", "perfumery" ou "steakhouse".</summary>
    string PlaceType,
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    int DurationMinutes,
    int PartySize,
    string? Phone,
    string? Note,
    string Status,
    string? StatusReason,
    string VisitorName,
    DateTime CreatedAtUtc,
    string? VisitorEmail = null,
    Guid? ServiceId = null,
    Guid? ProfessionalId = null,
    string? ServiceName = null,
    int? ServiceDurationMinutes = null,
    decimal? ServicePrice = null,
    string? ProfessionalName = null,
    IReadOnlyList<ReservationServiceResponse>? Services = null,
    string? CustomerAvatarUrl = null);

/// <summary>
/// Lista de reservas ({ items: [...] }): próximas primeiro (pendentes
/// e confirmadas que ainda não terminaram, início mais perto primeiro)
/// e depois o histórico (início mais recente primeiro). Vale para
/// /me/reservations e para a lista do dono.
/// </summary>
public record ReservationListResponse(
    IReadOnlyList<ReservationResponse> Items);

/// <summary>
/// Um local do dono no filtro da central de reservas
/// (GET /me/owner-reservations): id, nome, tipo (mesmo código de
/// placeType) e quantos pedidos pendentes não expirados ele tem —
/// o contador é do local inteiro, sem os filtros da consulta.
/// Só locais ativos entram (local desativado não aparece nem traz
/// reservas na central, igual às ações do dono, que respondem 404).
/// </summary>
public record OwnerReservationPlaceResponse(
    Guid Id,
    string Name,
    string Type,
    int PendingCount);

/// <summary>
/// Central de reservas do dono (GET /me/owner-reservations): as
/// reservas de TODOS os locais ativos do dono numa lista só, já com
/// placeId/placeName/placeType e visitorName/visitorEmail de cada
/// item (mesmo <see cref="ReservationResponse"/> da lista por local).
/// <paramref name="PendingCount"/> é o total de pendentes não
/// expiradas do dono (badge), sem os filtros da consulta — igual à
/// soma dos pendingCount de <paramref name="Places"/>, que lista os
/// locais ativos do dono (nome crescente) para o filtro da tela.
/// Sem locais ou sem reservas: items/places vazios e pendingCount 0.
/// </summary>
public record OwnerReservationsResponse(
    IReadOnlyList<ReservationResponse> Items,
    int PendingCount,
    IReadOnlyList<OwnerReservationPlaceResponse> Places);

/// <summary>
/// Configuração de reservas do local do dono
/// (PUT /parking-lots/{id}/reservations/settings): liga/desliga e a
/// capacidade reservável por horário sobreposto (1–200; vagas no
/// estacionamento, mesas nos demais (horários no estúdio)). Os dois campos são
/// obrigatórios — omitido/null é 400.
///
/// Agenda do estúdio de beleza (só beautyStudio): os quatro campos
/// opcionais configuram a agenda de verdade — omitido preserva o
/// valor atual. Ligar <paramref name="StudioBookingEnabled"/> exige
/// estúdio + plano Pro/Multi; desligar é sempre permitido.
/// <paramref name="SlotStepMinutes"/> é o passo da grade
/// (5/10/15/20/30/60), <paramref name="MinLeadMinutes"/> a
/// antecedência mínima (0–10080) e <paramref name="StudioAutoConfirm"/>
/// se o agendamento nasce confirmado. Configurar passo/antecedência/
/// confirmação com a agenda ligada exige Pro.
/// </summary>
public record UpdateReservationSettingsRequest(
    bool? Enabled,
    int? Capacity,
    bool? StudioBookingEnabled = null,
    bool? StudioAutoConfirm = null,
    int? SlotStepMinutes = null,
    int? MinLeadMinutes = null);

/// <summary>
/// Configuração de reservas como gravada (resposta do PUT de
/// settings), incluindo a agenda do estúdio (nos demais tipos os
/// quatro campos vêm com os padrões/desligada).
/// </summary>
public record ReservationSettingsResponse(
    bool ReservationsEnabled,
    int ReservationCapacity,
    bool StudioBookingEnabled,
    bool StudioAutoConfirm,
    int SlotStepMinutes,
    int MinLeadMinutes);

/// <summary>
/// Remarcar agendamento de estúdio (dono):
/// POST /parking-lots/{id}/reservations/{reservationId}/reschedule.
/// <paramref name="StartsAtUtc"/> é o novo início (futuro, em até 30
/// dias, num slot livre da grade); <paramref name="ProfessionalId"/>
/// opcional troca o profissional (omitido mantém o atual; o novo
/// precisa atender o serviço). O cliente é avisado.
/// </summary>
public record RescheduleReservationRequest(
    DateTime? StartsAtUtc,
    Guid? ProfessionalId = null);

/// <summary>
/// Motivo de uma ação do dono sobre a reserva: obrigatório ao recusar
/// (POST .../reject), opcional ao cancelar (POST .../cancel). Até 500
/// caracteres; fica em statusReason e vai no aviso ao visitante.
/// </summary>
public record ReservationReasonRequest(string? Reason);
