namespace Parking.Application.Dtos;

// Central de alertas da Maré (/me/notifications): o servidor gera os
// avisos, o front só lista/marca como lido e edita as preferências.
// type/category são os códigos de texto documentados em UserNotification;
// linkUrl é rota relativa do front ("/local/{id}", "/meus-cupons",
// "/conta", "/meus-locais").

/// <summary>Um aviso da central; isRead espelha readAtUtc != null.</summary>
public record NotificationResponse(
    Guid Id,
    string Type,
    string Category,
    string Title,
    string Body,
    string LinkUrl,
    Guid? PlaceId,
    DateTime CreatedAtUtc,
    DateTime? ReadAtUtc,
    bool IsRead);

/// <summary>Lista (recentes primeiro) + total de não lidos da conta.</summary>
public record NotificationListResponse(
    IReadOnlyList<NotificationResponse> Items,
    int UnreadCount);

/// <summary>Só o contador de não lidos (badge do header).</summary>
public record UnreadCountResponse(int UnreadCount);

/// <summary>Preferências por categoria; todas nascem true.</summary>
public record NotificationPreferencesResponse(
    bool Coupons,
    bool Movement,
    bool Decisions,
    /// <summary>Evento novo na agenda de local favorito (placeEventNew).</summary>
    bool Events,
    /// <summary>Pontos de fidelidade ganhos (pointsEarned).</summary>
    bool Points = true,
    /// <summary>Reservas: pedido/cancelamento (dono) e decisão (visitante).</summary>
    bool Reservations = true,
    /// <summary>
    /// Administração: solicitação de dono nova e local aguardando
    /// aprovação (adminOwnerRequest/adminPlacePending). Só dispara
    /// para conta administradora (Admin:Emails).
    /// </summary>
    bool Admin = true);

/// <summary>
/// PUT de preferências: coupons, movement e decisions são obrigatórios
/// (null/ausente é 400, para o front nunca desligar uma categoria sem
/// querer ao mandar payload parcial). events, points, reservations e
/// admin são as exceções de compatibilidade (categorias novas):
/// omitido/null PRESERVA o valor atual, para cliente antigo que ainda
/// não conhece o campo não desligar nem religar a categoria sem querer.
/// </summary>
public record UpdateNotificationPreferencesRequest(
    bool? Coupons,
    bool? Movement,
    bool? Decisions,
    bool? Events = null,
    bool? Points = null,
    bool? Reservations = null,
    bool? Admin = null);
