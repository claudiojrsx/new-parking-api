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
/// </summary>
public record CreateReservationRequest(
    DateTime? StartsAtUtc,
    int? DurationMinutes,
    int? PartySize,
    string? Phone,
    string? Note);

/// <summary>
/// Uma reserva, na visão do visitante (criação, /me/reservations,
/// cancelamento) e do dono (lista e ações em
/// /parking-lots/{id}/reservations). <paramref name="Status"/> é
/// "pending", "confirmed", "rejected", "cancelled", "completed",
/// "noShow" ou "expired"; <paramref name="StatusReason"/> traz o
/// motivo da recusa (obrigatório) ou do cancelamento pelo dono
/// (opcional). <paramref name="VisitorEmail"/> só vem na visão do
/// dono — na do visitante é null (o e-mail dela não precisa voltar).
/// </summary>
public record ReservationResponse(
    Guid Id,
    Guid PlaceId,
    string PlaceName,
    /// <summary>Tipo do local: "parking", "beachKiosk", "bar", "pizzeria", "cafe", "beautyStudio" ou "iceCreamShop".</summary>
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
    string? VisitorEmail = null);

/// <summary>
/// Lista de reservas ({ items: [...] }): próximas primeiro (pendentes
/// e confirmadas que ainda não terminaram, início mais perto primeiro)
/// e depois o histórico (início mais recente primeiro). Vale para
/// /me/reservations e para a lista do dono.
/// </summary>
public record ReservationListResponse(
    IReadOnlyList<ReservationResponse> Items);

/// <summary>
/// Configuração de reservas do local do dono
/// (PUT /parking-lots/{id}/reservations/settings): liga/desliga e a
/// capacidade reservável por horário sobreposto (1–200; vagas no
/// estacionamento, mesas nos demais (horários no estúdio)). Os dois campos são
/// obrigatórios — omitido/null é 400.
/// </summary>
public record UpdateReservationSettingsRequest(bool? Enabled, int? Capacity);

/// <summary>Configuração de reservas como gravada (resposta do PUT de settings).</summary>
public record ReservationSettingsResponse(
    bool ReservationsEnabled,
    int ReservationCapacity);

/// <summary>
/// Motivo de uma ação do dono sobre a reserva: obrigatório ao recusar
/// (POST .../reject), opcional ao cancelar (POST .../cancel). Até 500
/// caracteres; fica em statusReason e vai no aviso ao visitante.
/// </summary>
public record ReservationReasonRequest(string? Reason);
