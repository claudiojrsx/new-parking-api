using System.Globalization;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Central de alertas da Maré: lista/conta/marca como lido, preferências
/// por categoria e — o coração — a geração dos avisos, sempre no
/// servidor e sempre depois que a operação principal já gravou (aviso
/// que falha no dedupe nunca desfaz campanha, movimento ou decisão).
///
/// Tipos e quando nascem:
/// - couponNew (coupons): dono cria campanha ativa ou ativa campanha
///   pausada em local APROVADO → quem favoritou o local, exceto o dono.
///   Dedupe por conta+campanha: reativar não duplica.
/// - couponExpiring (coupons): preguiçoso e idempotente ao listar avisos
///   e ao pedir o contador — cupom pego pela conta, não usado, cuja
///   campanha vence em até 48h (e ainda não venceu). Um por claim.
/// - placeQuiet (movement): liveStatus de quiosque/bar muda PARA quiet
///   (de outro valor) → quem favoritou, exceto o dono.
/// - spotsAvailable (movement): estacionamento com 0 vagas volta a ter
///   vaga → quem favoritou, exceto o dono.
/// - placeEventNew (events): dono cria evento ativo ou reativa evento
///   pausado em local APROVADO → quem favoritou o local, exceto o dono.
///   Dedupe por conta+evento: reativar não duplica.
/// - pointsEarned (points): cupom vinculado à conta validado pelo dono
///   rendeu +10 pontos → a conta dona do cupom, exceto se for o dono do
///   local ou conta bloqueada. Dedupe por claim. Link /meus-pontos.
/// - reservationNew / reservationCancelledByVisitor (reservations):
///   pedido novo de reserva e cancelamento pelo visitante → o dono do
///   local. Link /meus-locais/{id}/reservas.
/// - reservationConfirmed / reservationRejected /
///   reservationCancelledByOwner (reservations): decisão do dono → o
///   visitante, com o motivo quando houver. Link /minhas-reservas.
///   Dedupe por reserva+tipo; nunca para o autor da ação nem para
///   conta bloqueada.
/// - ownerRequestApproved/Rejected, placeApproved/Rejected/Suspended
///   (decisions): decisões da administração para o solicitante/dono,
///   com o motivo quando houver (os e-mails existentes continuam).
/// - menuOrderNew / menuOrderCancelledByCustomer (reservations):
///   pedido novo da comanda digital e cancelamento pelo cliente → o
///   dono do local. Link /meus-locais/{id}/pedidos.
/// - menuOrderAccepted / menuOrderReady / menuOrderDelivered /
///   menuOrderRejected / menuOrderCancelledByOwner (reservations):
///   andamento do pedido → o cliente, com o motivo quando houver.
///   Link /meus-pedidos. A categoria é a de reservas de propósito: é a
///   preferência que o cliente/dono já conhece para "pedidos no local"
///   e não exige coluna/preferência nova; dedupe por pedido+tipo.
/// - adminOwnerRequest / adminPlacePending (admin): solicitação de
///   dono nova (cadastro como dono, visitante pedindo ou reenviando
///   após recusa) e local novo/reenvio aguardando aprovação → cada
///   conta administradora (Admin:Emails), exceto o autor da ação.
///   Dedupe pelo carimbo do envio (OwnerRequestedAtUtc /
///   SubmittedAtUtc): o mesmo evento não duplica e reenvio novo —
///   carimbo novo — gera aviso novo. Links /admin?aba=owners e
///   /admin?aba=queue.
///
/// Preferência desligada da categoria NÃO gera aviso novo. Anti-spam de
/// movimento: no máximo 1 aviso do mesmo tipo por conta+local a cada
/// 6h. Retenção preguiçosa ao listar/contar: apaga lidos há mais de 90
/// dias e mantém no máximo os 100 avisos mais recentes por conta.
///
/// Tempo real (SignalR) e avisos push no celular (Web Push/VAPID):
/// todo aviso gravado aqui empurra um notificationCreated para a conta
/// dona dele (payload mínimo + unreadCount já atualizado) e, se a conta
/// tiver assinatura push e o servidor tiver chaves VAPID, o mesmo aviso
/// vai para o celular dela com o app fechado — sempre depois da
/// gravação e sem nunca quebrar a operação principal. A emissão é
/// centralizada em SaveAndPushAsync, por onde passam TODOS os caminhos
/// de geração (inclusive o couponExpiring preguiçoso); a preferência de
/// categoria já barrou a geração, então nenhum canal reconfere.
/// </summary>
public class NotificationService(
    INotificationRepository notifications,
    IUserRepository users,
    IReservationRepository reservations,
    IRealtimeNotifier realtime,
    PushDeliveryService pushDelivery,
    AdminOptions adminOptions,
    PlanGate planGate,
    TimeProvider timeProvider)
{
    public const int DefaultTake = 50;
    public const int MaxTake = 100;
    public const int MaxKeptPerUser = 100;

    private static readonly TimeSpan MovementAntiSpamWindow = TimeSpan.FromHours(6);
    private static readonly TimeSpan CouponExpiringWindow = TimeSpan.FromHours(48);
    /// <summary>Lembrete de agendamento confirmado: nasce a 24h do horário.</summary>
    private static readonly TimeSpan StudioReminderWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan ReadRetention = TimeSpan.FromDays(90);

    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    // Códigos de tipo/categoria da API (contrato com o front).
    public const string TypeCouponNew = "couponNew";
    public const string TypeCouponExpiring = "couponExpiring";
    public const string TypePlaceQuiet = "placeQuiet";
    public const string TypeSpotsAvailable = "spotsAvailable";
    public const string TypeOwnerRequestApproved = "ownerRequestApproved";
    public const string TypeOwnerRequestRejected = "ownerRequestRejected";
    public const string TypePlaceApproved = "placeApproved";
    public const string TypePlaceRejected = "placeRejected";
    public const string TypePlaceSuspended = "placeSuspended";
    public const string TypePlaceTransferred = "placeTransferred";
    public const string TypePlaceEventNew = "placeEventNew";
    public const string TypePointsEarned = "pointsEarned";
    public const string TypeReservationNew = "reservationNew";
    public const string TypeReservationCancelledByVisitor =
        "reservationCancelledByVisitor";
    public const string TypeReservationConfirmed = "reservationConfirmed";
    public const string TypeReservationRejected = "reservationRejected";
    public const string TypeReservationCancelledByOwner =
        "reservationCancelledByOwner";
    public const string TypeReservationRescheduled = "reservationRescheduled";
    public const string TypeReservationReminder = "reservationReminder";
    public const string TypeMenuOrderNew = "menuOrderNew";
    public const string TypeMenuOrderCancelledByCustomer =
        "menuOrderCancelledByCustomer";
    public const string TypeMenuOrderAccepted = "menuOrderAccepted";
    public const string TypeMenuOrderReady = "menuOrderReady";
    public const string TypeMenuOrderDelivered = "menuOrderDelivered";
    public const string TypeMenuOrderRejected = "menuOrderRejected";
    public const string TypeMenuOrderCancelledByOwner =
        "menuOrderCancelledByOwner";
    public const string TypeMenuOrderPaymentClaimed =
        "menuOrderPaymentClaimed";
    public const string TypeMenuOrderPaymentConfirmed =
        "menuOrderPaymentConfirmed";
    public const string TypeMenuOrderPaymentRefunded =
        "menuOrderPaymentRefunded";
    public const string TypeMenuOrderSplitPaymentClaimed =
        "menuOrderSplitPaymentClaimed";
    public const string TypeMenuOrderSplitPaymentConfirmed =
        "menuOrderSplitPaymentConfirmed";
    public const string TypeAdminOwnerRequest = "adminOwnerRequest";
    public const string TypeAdminPlacePending = "adminPlacePending";

    public const string CategoryCoupons = "coupons";
    public const string CategoryMovement = "movement";
    public const string CategoryDecisions = "decisions";
    public const string CategoryEvents = "events";
    public const string CategoryPoints = "points";
    public const string CategoryReservations = "reservations";
    public const string CategoryAdmin = "admin";

    // ----- central (endpoints /me/notifications*) -----

    public async Task<NotificationListResponse> ListAsync(Guid userId, int? take,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        await PrepareAsync(user, cancellationToken);
        var clampedTake = Math.Clamp(take ?? DefaultTake, 1, MaxTake);
        var items = await notifications.ListByUserAsync(
            userId, clampedTake, cancellationToken);
        return new NotificationListResponse(
            items.Select(ToResponse).ToList(),
            await notifications.CountUnreadAsync(userId, cancellationToken));
    }

    public async Task<UnreadCountResponse> UnreadCountAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        await PrepareAsync(user, cancellationToken);
        return new UnreadCountResponse(
            await notifications.CountUnreadAsync(userId, cancellationToken));
    }

    /// <summary>
    /// Marca um aviso como lido e devolve o contador atualizado. Aviso de
    /// outra conta (ou inexistente) é 404 — isolamento total. Já lido é
    /// sucesso idempotente, sem trocar o carimbo original.
    /// </summary>
    public async Task<UnreadCountResponse> MarkReadAsync(Guid userId, Guid id,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var notification = await notifications.GetByIdForUserAsync(
            id, userId, cancellationToken)
            ?? throw new NotFoundException("Aviso não encontrado.");
        if (notification.ReadAtUtc is null)
        {
            notification.MarkRead(NowUtc());
            await notifications.SaveChangesAsync(cancellationToken);
        }
        return new UnreadCountResponse(
            await notifications.CountUnreadAsync(userId, cancellationToken));
    }

    public async Task<UnreadCountResponse> MarkAllReadAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        await notifications.MarkAllReadAsync(userId, NowUtc(), cancellationToken);
        return new UnreadCountResponse(0);
    }

    // ----- preferências (/me/notification-preferences) -----

    public async Task<NotificationPreferencesResponse> GetPreferencesAsync(
        Guid userId, CancellationToken cancellationToken = default) =>
        ToPreferences(await GetUserOrThrowAsync(userId, cancellationToken));

    public async Task<NotificationPreferencesResponse> UpdatePreferencesAsync(
        Guid userId, UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Coupons is null || request.Movement is null
            || request.Decisions is null)
            throw new ValidationException(
                "Informe as três preferências (coupons, movement e decisions), " +
                "true para receber ou false para não receber avisos da categoria.");
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        // events, points, reservations e admin são categorias novas:
        // omitido/null preserva o valor atual (cliente antigo não
        // desliga nem religa sem querer).
        user.SetNotificationPreferences(
            request.Coupons.Value, request.Movement.Value, request.Decisions.Value,
            request.Events ?? user.NotifyEvents,
            request.Points ?? user.NotifyPoints,
            request.Reservations ?? user.NotifyReservations,
            request.Admin ?? user.NotifyAdmin);
        await users.SaveChangesAsync(cancellationToken);
        return ToPreferences(user);
    }

    public static NotificationPreferencesResponse ToPreferences(User user) => new(
        user.NotifyCoupons, user.NotifyMovement, user.NotifyDecisions,
        user.NotifyEvents, user.NotifyPoints, user.NotifyReservations,
        user.NotifyAdmin);

    // ----- geração: cupons -----

    /// <summary>
    /// Campanha que acabou de ficar ativa (criada ativa ou reativada) em
    /// local aprovado: avisa quem favoritou, exceto o dono. Local não
    /// aprovado não gera (o cupom ainda não aparece para ninguém).
    /// </summary>
    public async Task NotifyCouponCampaignActivatedAsync(ParkingLot lot,
        CouponCampaign campaign, CancellationToken cancellationToken = default)
    {
        if (lot.ApprovalStatus != PlaceApprovalStatus.Approved || !lot.IsActive)
            return;
        // Aviso de marketing para quem favoritou (central + push) é
        // recurso Pro/Multi do dono: dono Plus cria o cupom, mas o
        // aviso couponNew só gera com pushMarketing liberado.
        if (!await planGate.HasAsync(lot.OwnerId, PlanFeature.PushMarketing,
                cancellationToken))
            return;
        var dedupeKey = CouponNewDedupeKey(campaign.Id);
        var recipientIds = await notifications.ListCouponRecipientIdsAsync(
            lot.Id, lot.OwnerId, dedupeKey, cancellationToken);
        if (recipientIds.Count == 0)
            return;
        var now = NowUtc();
        await SaveAndPushAsync(recipientIds.Select(userId => UserNotification.Create(
            userId, TypeCouponNew, CategoryCoupons,
            $"Novo cupom em {lot.Name}",
            $"\"{campaign.Title}\" já está valendo em {lot.Name}. " +
            "Pegue o seu antes que acabe!",
            $"/local/{lot.Id}", lot.Id, dedupeKey, now)).ToList(),
            cancellationToken);
    }

    // ----- geração: pontos de fidelidade -----

    /// <summary>
    /// Cupom vinculado validado rendeu pontos: avisa a conta dona do
    /// cupom (depois do commit da validação — aviso nunca desfaz o
    /// resgate). Não gera para o dono do local (ele validou o próprio
    /// cupom), para conta bloqueada nem com a preferência de pontos
    /// desligada. Dedupe por claim: um aviso por ganho, mesmo se a
    /// geração rodar de novo.
    /// </summary>
    public async Task NotifyPointsEarnedAsync(PointsEarnedInfo earned,
        CancellationToken cancellationToken = default)
    {
        if (earned.UserId == earned.PlaceOwnerId)
            return;
        var user = await users.GetByIdAsync(earned.UserId, cancellationToken);
        if (user is null || user.IsBlocked || !user.NotifyPoints)
            return;
        await SaveAndPushAsync([UserNotification.Create(
            earned.UserId, TypePointsEarned, CategoryPoints,
            $"Você ganhou {earned.Points} pontos!",
            $"+{earned.Points} pontos {earned.ReasonText} em {earned.PlaceName}. " +
            "Veja seu saldo e as recompensas em Meus pontos.",
            "/meus-pontos", earned.PlaceId,
            earned.DedupeKey, NowUtc())],
            cancellationToken);
    }

    // ----- geração: reservas de mesa/vaga -----

    /// <summary>
    /// Pedido novo de reserva: avisa o dono do local (depois do commit
    /// do pedido — aviso nunca desfaz a reserva). Não gera para o
    /// autor, para conta bloqueada nem com a preferência de reservas
    /// desligada. Dedupe por reserva+tipo.
    /// </summary>
    public Task NotifyReservationCreatedAsync(Reservation reservation,
        ParkingLot lot, string visitorName,
        CancellationToken cancellationToken = default) =>
        NotifyReservationAsync(
            recipientId: lot.OwnerId, authorId: reservation.UserId,
            TypeReservationNew,
            $"Nova reserva em {lot.Name}",
            lot.Type == PlaceType.Parking
                ? $"{visitorName} pediu reserva de {reservation.PartySize} " +
                  $"vaga(s) para {FormatWhen(reservation.StartsAtUtc)} " +
                  $"({reservation.DurationMinutes} min) em {lot.Name}. " +
                  "Confirme ou recuse em Reservas."
                : reservation.IsStudioBooking
                    ? $"{visitorName} agendou {reservation.ServiceName} com " +
                      $"{reservation.ProfessionalName} para " +
                      $"{FormatWhen(reservation.StartsAtUtc)} " +
                      $"({reservation.DurationMinutes} min) em {lot.Name}." +
                      StudioTotalSuffix(reservation) +
                      (reservation.Status == Reservation.StatusConfirmed
                          ? " Já está confirmado (confirmação automática)."
                          : " Confirme ou recuse em Reservas.")
                    : lot.Type == PlaceType.BeautyStudio
                    ? $"{visitorName} pediu um horário para {reservation.PartySize} " +
                      $"pessoa(s) em {FormatWhen(reservation.StartsAtUtc)} " +
                      $"({reservation.DurationMinutes} min) em {lot.Name}. " +
                      "Confirme ou recuse em Reservas."
                    : $"{visitorName} pediu uma mesa para {reservation.PartySize} " +
                      $"pessoa(s) em {FormatWhen(reservation.StartsAtUtc)} " +
                      $"({reservation.DurationMinutes} min) em {lot.Name}. " +
                      "Confirme ou recuse em Reservas.",
            $"/meus-locais/{lot.Id}/reservas", lot.Id, reservation.Id,
            cancellationToken);

    /// <summary>Visitante cancelou a reserva: avisa o dono do local.</summary>
    public Task NotifyReservationCancelledByVisitorAsync(
        Reservation reservation, ParkingLot lot, string visitorName,
        CancellationToken cancellationToken = default) =>
        NotifyReservationAsync(
            recipientId: lot.OwnerId, authorId: reservation.UserId,
            TypeReservationCancelledByVisitor,
            $"Reserva cancelada em {lot.Name}",
            $"{visitorName} cancelou a reserva de " +
            $"{FormatWhen(reservation.StartsAtUtc)} em {lot.Name}.",
            $"/meus-locais/{lot.Id}/reservas", lot.Id, reservation.Id,
            cancellationToken);

    /// <summary>Dono confirmou a reserva: avisa o visitante.</summary>
    public Task NotifyReservationConfirmedAsync(Reservation reservation,
        ParkingLot lot, CancellationToken cancellationToken = default) =>
        NotifyReservationAsync(
            recipientId: reservation.UserId, authorId: lot.OwnerId,
            TypeReservationConfirmed,
            $"Reserva confirmada em {lot.Name}",
            reservation.IsStudioBooking
                ? $"Seu agendamento de {reservation.ServiceName} com " +
                  $"{reservation.ProfessionalName} em {lot.Name} para " +
                  $"{FormatWhen(reservation.StartsAtUtc)} " +
                  $"({reservation.DurationMinutes} min) foi confirmado." +
                  StudioTotalSuffix(reservation) + " Te esperamos!"
                : $"Sua reserva em {lot.Name} para " +
                  $"{FormatWhen(reservation.StartsAtUtc)} " +
                  $"({reservation.DurationMinutes} min, {reservation.PartySize} " +
                  "pessoa(s)) foi confirmada. Te esperamos!",
            "/minhas-reservas", lot.Id, reservation.Id, cancellationToken);

    /// <summary>Dono recusou a reserva (com motivo): avisa o visitante.</summary>
    public Task NotifyReservationRejectedAsync(Reservation reservation,
        ParkingLot lot, string? reason,
        CancellationToken cancellationToken = default) =>
        NotifyReservationAsync(
            recipientId: reservation.UserId, authorId: lot.OwnerId,
            TypeReservationRejected,
            $"Reserva recusada em {lot.Name}",
            $"Sua reserva em {lot.Name} para " +
            $"{FormatWhen(reservation.StartsAtUtc)} não pôde ser aceita." +
            ReasonSuffix(reason) +
            " Tente outro horário em Minhas reservas.",
            "/minhas-reservas", lot.Id, reservation.Id, cancellationToken);

    /// <summary>Dono cancelou a reserva (motivo opcional): avisa o visitante.</summary>
    public Task NotifyReservationCancelledByOwnerAsync(
        Reservation reservation, ParkingLot lot, string? reason,
        CancellationToken cancellationToken = default) =>
        NotifyReservationAsync(
            recipientId: reservation.UserId, authorId: lot.OwnerId,
            TypeReservationCancelledByOwner,
            $"Reserva cancelada em {lot.Name}",
            $"Sua reserva em {lot.Name} para " +
            $"{FormatWhen(reservation.StartsAtUtc)} foi cancelada pelo " +
            "local." + ReasonSuffix(reason),
            "/minhas-reservas", lot.Id, reservation.Id, cancellationToken);

    /// <summary>
    /// Dono remarcou o agendamento de estúdio: avisa o cliente com o
    /// horário novo. Tipo próprio (reservationRescheduled) e dedupe
    /// por reserva + horário novo: remarcar de novo para outro horário
    /// avisa de novo, sem colidir com o aviso de confirmação.
    /// </summary>
    public async Task NotifyReservationRescheduledAsync(Reservation reservation,
        ParkingLot lot, CancellationToken cancellationToken = default)
    {
        if (reservation.UserId == lot.OwnerId)
            return;
        var recipient = await users.GetByIdAsync(
            reservation.UserId, cancellationToken);
        if (recipient is null || recipient.IsBlocked
            || !recipient.NotifyReservations)
            return;
        await SaveAndPushAsync([UserNotification.Create(
            reservation.UserId, TypeReservationRescheduled,
            CategoryReservations,
            $"Agendamento remarcado em {lot.Name}",
            $"Seu agendamento de {reservation.ServiceName} com " +
            $"{reservation.ProfessionalName} em {lot.Name} foi remarcado " +
            $"para {FormatWhen(reservation.StartsAtUtc)} " +
            $"({reservation.DurationMinutes} min)." +
            StudioTotalSuffix(reservation),
            "/minhas-reservas", lot.Id, RescheduledDedupeKey(reservation),
            NowUtc())], cancellationToken);
    }

    private static string RescheduledDedupeKey(Reservation reservation) =>
        $"reservationRescheduled:{reservation.Id}:" +
        $"{reservation.StartsAtUtc.Ticks}";

    /// <summary>
    /// Núcleo dos avisos de reserva: um destinatário só, nunca o autor
    /// da ação, nunca conta bloqueada nem com a preferência de reservas
    /// desligada; dedupe por reserva+tipo (índice único da central).
    /// </summary>
    private async Task NotifyReservationAsync(Guid recipientId, Guid authorId,
        string type, string title, string body, string linkUrl, Guid placeId,
        Guid reservationId, CancellationToken cancellationToken)
    {
        if (recipientId == authorId)
            return;
        var recipient = await users.GetByIdAsync(recipientId, cancellationToken);
        if (recipient is null || recipient.IsBlocked
            || !recipient.NotifyReservations)
            return;
        await SaveAndPushAsync([UserNotification.Create(
            recipientId, type, CategoryReservations, title, body, linkUrl,
            placeId, $"{type}:{reservationId}", NowUtc())],
            cancellationToken);
    }

    // ----- geração: comanda digital (pedido pelo cardápio) -----

    /// <summary>Pedido novo da comanda: avisa o dono do local.</summary>
    public Task NotifyMenuOrderCreatedAsync(MenuOrder order, ParkingLot lot,
        string customerName, CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: lot.OwnerId, authorId: order.UserId,
            TypeMenuOrderNew,
            $"Novo pedido em {lot.Name}",
            $"{customerName} fez um pedido de {FormatMoney(order.Total)}" +
            (order.TableName is { } table ? $" na {table}" : string.Empty) +
            $" em {lot.Name}. Aceite ou recuse em Pedidos.",
            $"/meus-locais/{lot.Id}/pedidos", lot.Id, order.Id,
            cancellationToken);

    /// <summary>Cliente cancelou o pedido (antes do aceite): avisa o dono.</summary>
    public Task NotifyMenuOrderCancelledByCustomerAsync(MenuOrder order,
        ParkingLot lot, string customerName,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: lot.OwnerId, authorId: order.UserId,
            TypeMenuOrderCancelledByCustomer,
            $"Pedido cancelado em {lot.Name}",
            $"{customerName} cancelou o pedido de " +
            $"{FormatMoney(order.Total)} em {lot.Name}.",
            $"/meus-locais/{lot.Id}/pedidos", lot.Id, order.Id,
            cancellationToken);

    /// <summary>Dono aceitou o pedido: avisa o cliente.</summary>
    public Task NotifyMenuOrderAcceptedAsync(MenuOrder order, ParkingLot lot,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderAccepted,
            $"Pedido aceito em {lot.Name}",
            $"Seu pedido em {lot.Name} foi aceito e já está sendo " +
            "preparado. Avisamos quando ficar pronto!",
            "/meus-pedidos", lot.Id, order.Id, cancellationToken);

    /// <summary>Pedido pronto: avisa o cliente.</summary>
    public Task NotifyMenuOrderReadyAsync(MenuOrder order, ParkingLot lot,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderReady,
            $"Pedido pronto em {lot.Name}",
            $"Seu pedido em {lot.Name} está pronto. Bom apetite!",
            "/meus-pedidos", lot.Id, order.Id, cancellationToken);

    /// <summary>Pedido entregue: avisa o cliente.</summary>
    public Task NotifyMenuOrderDeliveredAsync(MenuOrder order, ParkingLot lot,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderDelivered,
            $"Pedido entregue em {lot.Name}",
            $"Seu pedido em {lot.Name} foi entregue. Obrigado pela visita!",
            "/meus-pedidos", lot.Id, order.Id, cancellationToken);

    /// <summary>Dono recusou o pedido (com motivo): avisa o cliente.</summary>
    public Task NotifyMenuOrderRejectedAsync(MenuOrder order, ParkingLot lot,
        string? reason, CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderRejected,
            $"Pedido recusado em {lot.Name}",
            $"Seu pedido em {lot.Name} não pôde ser aceito." +
            ReasonSuffix(reason) +
            " Fale com o atendente ou tente de novo em Meus pedidos.",
            "/meus-pedidos", lot.Id, order.Id, cancellationToken);

    /// <summary>Dono cancelou o pedido (motivo opcional): avisa o cliente.</summary>
    public Task NotifyMenuOrderCancelledByOwnerAsync(MenuOrder order,
        ParkingLot lot, string? reason,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderCancelledByOwner,
            $"Pedido cancelado em {lot.Name}",
            $"Seu pedido em {lot.Name} foi cancelado pelo local." +
            ReasonSuffix(reason),
            "/meus-pedidos", lot.Id, order.Id, cancellationToken);

    /// <summary>Cliente avisou que pagou o Pix do pedido: avisa o dono para conferir.</summary>
    public Task NotifyMenuOrderPaymentClaimedAsync(MenuOrder order,
        ParkingLot lot, string customerName,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: lot.OwnerId, authorId: order.UserId,
            TypeMenuOrderPaymentClaimed,
            $"Pix avisado em {lot.Name}",
            $"{customerName} avisou que pagou {FormatMoney(order.Total)} " +
            $"no Pix em {lot.Name}. Confira no seu banco e confirme em Pedidos.",
            $"/meus-locais/{lot.Id}/pedidos", lot.Id, order.Id,
            cancellationToken);

    /// <summary>Dono confirmou o pagamento do pedido: avisa o cliente.</summary>
    public Task NotifyMenuOrderPaymentConfirmedAsync(MenuOrder order,
        ParkingLot lot, CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderPaymentConfirmed,
            $"Pagamento confirmado em {lot.Name}",
            $"{lot.Name} confirmou o pagamento de " +
            $"{FormatMoney(order.Total)} do seu pedido. Obrigado!",
            "/meus-pedidos", lot.Id, order.Id, cancellationToken);

    /// <summary>Dono marcou estorno manual do pedido: avisa o cliente.</summary>
    public Task NotifyMenuOrderPaymentRefundedAsync(MenuOrder order,
        ParkingLot lot, CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderPaymentRefunded,
            $"Estorno marcado em {lot.Name}",
            $"{lot.Name} marcou como estornado o pagamento de " +
            $"{FormatMoney(order.Total)} do seu pedido. Se o valor não " +
            "voltar, fale com o atendente.",
            "/meus-pedidos", lot.Id, order.Id, cancellationToken);

    /// <summary>Cliente avisou que pagou uma parte da divisão: avisa o dono.</summary>
    public Task NotifyMenuOrderSplitPaymentClaimedAsync(MenuOrder order,
        ParkingLot lot, MenuOrderSplitPart part, string customerName,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: lot.OwnerId, authorId: order.UserId,
            TypeMenuOrderSplitPaymentClaimed,
            $"Pix de parte avisado em {lot.Name}",
            $"{customerName} avisou que pagou a parte {part.Index} " +
            $"({FormatMoney(part.Amount)}) da conta dividida em " +
            $"{lot.Name}. Confira no seu banco e confirme em Pedidos.",
            $"/meus-locais/{lot.Id}/pedidos", lot.Id, order.Id,
            cancellationToken, dedupeSuffix: part.Id.ToString());

    /// <summary>Dono confirmou uma parte da divisão: avisa o cliente.</summary>
    public Task NotifyMenuOrderSplitPaymentConfirmedAsync(MenuOrder order,
        ParkingLot lot, MenuOrderSplitPart part,
        CancellationToken cancellationToken = default) =>
        NotifyMenuOrderAsync(
            recipientId: order.UserId, authorId: lot.OwnerId,
            TypeMenuOrderSplitPaymentConfirmed,
            $"Parte confirmada em {lot.Name}",
            $"{lot.Name} confirmou a parte {part.Index} " +
            $"({FormatMoney(part.Amount)}) da conta dividida do seu pedido.",
            "/meus-pedidos", lot.Id, order.Id, cancellationToken,
            dedupeSuffix: part.Id.ToString());

    /// <summary>
    /// Núcleo dos avisos da comanda: mesmo desenho dos de reserva (um
    /// destinatário, nunca o autor, nunca conta bloqueada nem com a
    /// preferência de reservas desligada; dedupe por pedido+tipo).
    /// </summary>
    private async Task NotifyMenuOrderAsync(Guid recipientId, Guid authorId,
        string type, string title, string body, string linkUrl, Guid placeId,
        Guid orderId, CancellationToken cancellationToken,
        string? dedupeSuffix = null)
    {
        if (recipientId == authorId)
            return;
        var recipient = await users.GetByIdAsync(recipientId, cancellationToken);
        if (recipient is null || recipient.IsBlocked
            || !recipient.NotifyReservations)
            return;
        // Dedupe por pedido+tipo; parte da divisão entra no sufixo
        // para cada parte avisar uma vez, sem bloquear as outras.
        var dedupeKey = dedupeSuffix is null
            ? $"{type}:{orderId}"
            : $"{type}:{orderId}:{dedupeSuffix}";
        await SaveAndPushAsync([UserNotification.Create(
            recipientId, type, CategoryReservations, title, body, linkUrl,
            placeId, dedupeKey, NowUtc())],
            cancellationToken);
    }

    private static string FormatMoney(decimal value) =>
        value.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));

    /// <summary>
    /// Total do agendamento de estúdio para o texto do aviso (vários
    /// serviços somam; ServiceName já traz os nomes unidos). Preço
    /// total zero/ausente é "consultar": o aviso omite o valor em vez
    /// de mostrar R$ 0,00.
    /// </summary>
    private static string StudioTotalSuffix(Reservation reservation) =>
        reservation.ServicePrice is { } total && total > 0
            ? $" Total: {FormatMoney(total)}."
            : string.Empty;

    /// <summary>Quando a reserva acontece, em português e no fuso de SP.</summary>
    private static string FormatWhen(DateTime startsAtUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(startsAtUtc, DateTimeKind.Utc),
            SaoPauloTimeZone);
        return local.ToString("dd/MM/yyyy 'às' HH:mm",
            CultureInfo.InvariantCulture);
    }

    // ----- geração: agenda de eventos -----

    /// <summary>
    /// Evento da agenda que acabou de ficar ativo (criado ativo ou
    /// reativado) em local aprovado: avisa quem favoritou, exceto o
    /// dono. Local não aprovado não gera (a agenda ainda não aparece
    /// para ninguém) e aprovar o local depois não gera retroativo — o
    /// aviso só nasce na criação/reativação do evento. Dedupe por
    /// conta+evento: reativar de novo não duplica.
    /// </summary>
    public async Task NotifyPlaceEventActivatedAsync(ParkingLot lot,
        PlaceEvent placeEvent, CancellationToken cancellationToken = default)
    {
        if (lot.ApprovalStatus != PlaceApprovalStatus.Approved || !lot.IsActive)
            return;
        // Mesmo desenho do couponNew: agenda é Plus, mas o aviso de
        // marketing placeEventNew para quem favoritou é Pro/Multi.
        if (!await planGate.HasAsync(lot.OwnerId, PlanFeature.PushMarketing,
                cancellationToken))
            return;
        var dedupeKey = PlaceEventNewDedupeKey(placeEvent.Id);
        var recipientIds = await notifications.ListEventRecipientIdsAsync(
            lot.Id, lot.OwnerId, dedupeKey, cancellationToken);
        if (recipientIds.Count == 0)
            return;
        var now = NowUtc();
        await SaveAndPushAsync(recipientIds.Select(userId => UserNotification.Create(
            userId, TypePlaceEventNew, CategoryEvents,
            $"Novo evento em {lot.Name}",
            $"\"{placeEvent.Title}\" em {lot.Name}: {WhenLabel(placeEvent)}. " +
            "Confira a agenda do local!",
            $"/local/{lot.Id}", lot.Id, dedupeKey, now)).ToList(),
            cancellationToken);
    }

    /// <summary>
    /// Quando o evento acontece, em português: "toda sexta às 18:00" no
    /// semanal; "no dia 31/12/2026 às 22:00" no único.
    /// </summary>
    private static string WhenLabel(PlaceEvent placeEvent)
    {
        var start = PlaceEventService.Format(placeEvent.StartTime);
        if (placeEvent.Recurrence == PlaceEventRecurrence.Weekly
            && placeEvent.Weekday is { } weekday)
            return $"toda {WeekdayLabel(weekday)} às {start}";
        var date = placeEvent.EventDate?.ToString(
            "dd/MM/yyyy", CultureInfo.InvariantCulture);
        return date is null ? $"às {start}" : $"no dia {date} às {start}";
    }

    private static string WeekdayLabel(DayOfWeek weekday) => weekday switch
    {
        DayOfWeek.Sunday => "domingo",
        DayOfWeek.Monday => "segunda",
        DayOfWeek.Tuesday => "terça",
        DayOfWeek.Wednesday => "quarta",
        DayOfWeek.Thursday => "quinta",
        DayOfWeek.Friday => "sexta",
        _ => "sábado",
    };

    // ----- geração: movimento/vagas -----

    /// <summary>Quiosque/bar que acabou de ficar tranquilo (transição para quiet).</summary>
    public async Task NotifyPlaceQuietAsync(ParkingLot lot,
        CancellationToken cancellationToken = default)
    {
        // Movimento em si é do Essencial (sem trava), mas avisar quem
        // favoritou que o local ficou tranquilo é marketing Pro/Multi.
        if (!await planGate.HasAsync(lot.OwnerId, PlanFeature.PushMarketing,
                cancellationToken))
            return;
        var recipientIds = await MovementRecipientsAsync(
            lot, TypePlaceQuiet, cancellationToken);
        if (recipientIds.Count == 0)
            return;
        var now = NowUtc();
        await SaveAndPushAsync(recipientIds.Select(userId => UserNotification.Create(
            userId, TypePlaceQuiet, CategoryMovement,
            $"{lot.Name} está tranquilo agora",
            $"O movimento em {lot.Name} caiu para tranquilo. Bom momento para ir!",
            $"/local/{lot.Id}", lot.Id, dedupeKey: null, now)).ToList(),
            cancellationToken);
    }

    /// <summary>Estacionamento que estava com 0 vagas e voltou a ter vaga.</summary>
    public async Task NotifySpotsAvailableAsync(ParkingLot lot, int availableSpots,
        CancellationToken cancellationToken = default)
    {
        // Idem placeQuiet: vaga livre continua visível na busca para
        // todo mundo; o aviso a quem favoritou é Pro/Multi do dono.
        if (!await planGate.HasAsync(lot.OwnerId, PlanFeature.PushMarketing,
                cancellationToken))
            return;
        var recipientIds = await MovementRecipientsAsync(
            lot, TypeSpotsAvailable, cancellationToken);
        if (recipientIds.Count == 0)
            return;
        var now = NowUtc();
        await SaveAndPushAsync(recipientIds.Select(userId => UserNotification.Create(
            userId, TypeSpotsAvailable, CategoryMovement,
            $"Vagas livres em {lot.Name}",
            availableSpots == 1
                ? $"{lot.Name} voltou a ter vaga livre (1 agora)."
                : $"{lot.Name} voltou a ter vagas livres ({availableSpots} agora).",
            $"/local/{lot.Id}", lot.Id, dedupeKey: null, now)).ToList(),
            cancellationToken);
    }

    private Task<IReadOnlyList<Guid>> MovementRecipientsAsync(ParkingLot lot,
        string type, CancellationToken cancellationToken) =>
        notifications.ListMovementRecipientIdsAsync(
            lot.Id, lot.OwnerId, type, NowUtc() - MovementAntiSpamWindow,
            cancellationToken);

    // ----- geração: decisões da administração -----

    /// <summary>Decisão sobre a solicitação de dono, para o solicitante.</summary>
    public async Task NotifyOwnerRequestDecisionAsync(User user, bool approved,
        string? reason, CancellationToken cancellationToken = default)
    {
        if (!user.NotifyDecisions || user.IsBlocked)
            return;
        var establishment = user.OwnerRequestEstablishmentName;
        var notification = approved
            ? UserNotification.Create(user.Id, TypeOwnerRequestApproved,
                CategoryDecisions,
                "Acesso de dono aprovado",
                establishment is null
                    ? "Sua solicitação de dono foi aprovada. " +
                      "Já pode cadastrar seu estabelecimento na Maré."
                    : $"Sua solicitação para {establishment} foi aprovada. " +
                      "Já pode cadastrar seu estabelecimento na Maré.",
                "/meus-locais", placeId: null, dedupeKey: null, NowUtc())
            : UserNotification.Create(user.Id, TypeOwnerRequestRejected,
                CategoryDecisions,
                "Solicitação de dono recusada",
                (establishment is null
                    ? "Sua solicitação de dono não foi aprovada desta vez."
                    : $"Sua solicitação para {establishment} não foi aprovada desta vez.")
                + ReasonSuffix(reason)
                + " Você pode ajustar os dados e reenviar em Minha conta.",
                "/conta", placeId: null, dedupeKey: null, NowUtc());
        await SaveAndPushAsync([notification], cancellationToken);
    }

    /// <summary>
    /// Decisão sobre um local, para o dono dele. <paramref name="type"/>
    /// é placeApproved (aprovação ou reativação — <paramref name="reactivated"/>
    /// troca o texto), placeRejected ou placeSuspended.
    /// </summary>
    public async Task NotifyPlaceDecisionAsync(ParkingLot lot, string type,
        string? reason, bool reactivated = false,
        CancellationToken cancellationToken = default)
    {
        var owner = lot.Owner
            ?? await users.GetByIdAsync(lot.OwnerId, cancellationToken);
        if (owner is null || !owner.NotifyDecisions || owner.IsBlocked)
            return;
        var (title, body) = type switch
        {
            TypePlaceApproved when reactivated => (
                "Local de volta ao ar",
                $"{lot.Name} foi reativado e voltou a aparecer na busca da Maré."),
            TypePlaceApproved => (
                "Local aprovado",
                $"{lot.Name} foi aprovado e já aparece na busca da Maré."),
            TypePlaceRejected => (
                "Local recusado",
                $"{lot.Name} não foi aprovado." + ReasonSuffix(reason) +
                " Ajuste o cadastro e reenvie para análise."),
            TypePlaceSuspended => (
                "Local suspenso",
                $"{lot.Name} foi suspenso e saiu da busca da Maré." +
                ReasonSuffix(reason)),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type,
                "Tipo de decisão de local desconhecido."),
        };
        await SaveAndPushAsync([UserNotification.Create(
            owner.Id, type, CategoryDecisions, title, body,
            "/meus-locais", lot.Id, dedupeKey: null, NowUtc())],
            cancellationToken);
    }

    /// <summary>
    /// Local transferido para esta conta (pelo dono anterior ou pela
    /// administração): avisa o novo dono na central (+ SignalR/push),
    /// respeitando a preferência de decisões e conta bloqueada.
    /// </summary>
    public async Task NotifyPlaceTransferredAsync(ParkingLot lot, User newOwner,
        string previousOwnerName, CancellationToken cancellationToken = default)
    {
        if (!newOwner.NotifyDecisions || newOwner.IsBlocked)
            return;
        await SaveAndPushAsync([UserNotification.Create(
            newOwner.Id, TypePlaceTransferred, CategoryDecisions,
            "Local transferido para você",
            $"{lot.Name} agora é seu na Maré (transferido por " +
            $"{previousOwnerName}). Ele já está em Meus locais, com " +
            "dados, cardápio, reservas e pedidos como estavam.",
            "/meus-locais", lot.Id, dedupeKey: null, NowUtc())],
            cancellationToken);
    }

    // ----- geração: avisos para a administração -----

    /// <summary>
    /// Solicitação de dono que acabou de nascer (cadastro como dono,
    /// visitante pedindo ou reenviando após recusa — quem chama já
    /// gravou a solicitação): avisa cada conta administradora
    /// (Admin:Emails), exceto o próprio solicitante se ele for admin
    /// (outro admin recebe), nunca não-admin, nunca conta bloqueada
    /// nem com a preferência admin desligada. Dedupe pelo carimbo do
    /// envio: gerar de novo para o mesmo envio não duplica; reenvio
    /// após recusa carimba de novo e gera aviso novo. Como todo aviso,
    /// sai pelo SaveAndPushAsync (central + SignalR + Web Push, sem
    /// código extra por tipo/categoria).
    /// </summary>
    public async Task NotifyAdminsOwnerRequestAsync(User requester,
        CancellationToken cancellationToken = default)
    {
        if (requester.OwnerAccessStatus != OwnerAccessStatus.Pending
            || requester.OwnerRequestedAtUtc is not { } requestedAtUtc)
            return;
        var establishment = requester.OwnerRequestEstablishmentName;
        var typeLabel = requester.OwnerRequestPlaceType is { } placeType
            ? PlaceTypeLabel(placeType)
            : null;
        var city = requester.OwnerRequestCity;
        var detail = string.Join(", ",
            new[] { typeLabel, city }.Where(part => !string.IsNullOrWhiteSpace(part)));
        var title = establishment is null
            ? "Nova solicitação de dono"
            : $"Nova solicitação de dono: {establishment}";
        var body = establishment is null
            ? $"{requester.Name} solicitou acesso de dono na Maré. " +
              "Aprove ou recuse na Administração."
            : $"{requester.Name} solicitou acesso de dono para " +
              $"{establishment}" +
              (detail.Length > 0 ? $" ({detail})" : string.Empty) +
              ". Aprove ou recuse na Administração.";
        await NotifyAdminsAsync(requester.Id, TypeAdminOwnerRequest,
            title, body, "/admin?aba=owners", placeId: null,
            $"adminOwnerRequest:{requester.Id}:{requestedAtUtc.Ticks}",
            cancellationToken);
    }

    /// <summary>
    /// Local que acabou de entrar na fila de aprovação (cadastro novo
    /// nasce pending; local recusado reenviado volta a pending — quem
    /// chama já gravou): avisa cada conta administradora, exceto o
    /// dono se ele for admin (outro admin recebe), nunca não-admin,
    /// nunca conta bloqueada nem com a preferência admin desligada.
    /// Dedupe pelo carimbo do envio (SubmittedAtUtc): o mesmo envio
    /// não duplica; reenvio novo gera aviso novo.
    /// <paramref name="resubmitted"/> só troca o texto (novo ×
    /// reenviado).
    /// </summary>
    public async Task NotifyAdminsPlacePendingAsync(ParkingLot lot,
        bool resubmitted, CancellationToken cancellationToken = default)
    {
        if (lot.ApprovalStatus != PlaceApprovalStatus.Pending)
            return;
        var owner = lot.Owner
            ?? await users.GetByIdAsync(lot.OwnerId, cancellationToken);
        var byOwner = owner is null ? string.Empty : $" por {owner.Name}";
        var title = resubmitted
            ? $"Local reenviado para aprovação: {lot.Name}"
            : $"Novo local aguardando aprovação: {lot.Name}";
        var body = resubmitted
            ? $"{lot.Name} ({PlaceTypeLabel(lot.Type)}) foi ajustado{byOwner} " +
              "e reenviado para análise. Aprove ou recuse na Administração."
            : $"{lot.Name} ({PlaceTypeLabel(lot.Type)}) foi cadastrado{byOwner} " +
              "e aguarda aprovação. Aprove ou recuse na Administração.";
        // Local antigo sem carimbo de envio: o Id sozinho dedupa o
        // cadastro; reenvio sempre carimba (SubmitForReview).
        var submittedTicks = lot.SubmittedAtUtc?.Ticks ?? 0;
        await NotifyAdminsAsync(lot.OwnerId, TypeAdminPlacePending,
            title, body, "/admin?aba=queue", lot.Id,
            $"adminPlacePending:{lot.Id}:{submittedTicks}",
            cancellationToken);
    }

    /// <summary>
    /// Núcleo dos avisos admin: resolve os destinatários (contas com
    /// e-mail em Admin:Emails, preferência admin ligada, não
    /// bloqueadas, sem o autor e ainda sem este dedupe) e grava a
    /// leva pelo ponto único SaveAndPushAsync — SignalR e Web Push
    /// disparam a partir do aviso gravado, sem filtro por tipo.
    /// </summary>
    private async Task NotifyAdminsAsync(Guid authorId, string type,
        string title, string body, string linkUrl, Guid? placeId,
        string dedupeKey, CancellationToken cancellationToken)
    {
        // E-mail gravado é sempre minúsculo (User.Create); a lista do
        // servidor pode vir com caixa/espaços — normaliza para casar
        // também no PostgreSQL (comparação sensível à caixa).
        var adminEmails = adminOptions.Emails
            .Select(email => email?.Trim().ToLowerInvariant())
            .Where(email => !string.IsNullOrEmpty(email))
            .Select(email => email!)
            .Distinct()
            .ToList();
        if (adminEmails.Count == 0)
            return;
        var recipientIds = await notifications.ListAdminRecipientIdsAsync(
            adminEmails, authorId, dedupeKey, cancellationToken);
        if (recipientIds.Count == 0)
            return;
        var now = NowUtc();
        await SaveAndPushAsync(recipientIds.Select(userId => UserNotification.Create(
            userId, type, CategoryAdmin, title, body, linkUrl, placeId,
            dedupeKey, now)).ToList(),
            cancellationToken);
    }

    /// <summary>Nome do tipo em português, para o texto dos avisos admin.</summary>
    private static string PlaceTypeLabel(PlaceType type) => type switch
    {
        PlaceType.BeachKiosk => "quiosque de praia",
        PlaceType.Bar => "bar",
        PlaceType.Pizzeria => "pizzaria",
        PlaceType.Cafe => "café",
        PlaceType.BeautyStudio => "estúdio de beleza",
        PlaceType.IceCreamShop => "sorveteria",
        PlaceType.Bakery => "padaria",
        PlaceType.Perfumery => "perfumaria",
        PlaceType.Steakhouse => "churrascaria",
        _ => "estacionamento",
    };

    private static string ReasonSuffix(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? string.Empty : $" Motivo: {reason.Trim()}";

    /// <summary>
    /// Ponto único de gravação + entrega de TODOS os avisos: grava a
    /// leva e, só depois da gravação, empurra um notificationCreated
    /// (SignalR) para cada conta dona de aviso novo, com o unreadCount
    /// já contando a leva inteira, e entrega o mesmo aviso por Web
    /// Push para as assinaturas push da conta (app fechado). Se a
    /// gravação perder a corrida de dedupe (TrySaveChanges false: outro
    /// fluxo gravou o mesmo aviso), nada é empurrado daqui — quem
    /// gravou empurra o dele, e o badge nunca conta aviso duplicado.
    /// Falha de entrega nunca volta para cá (contratos do
    /// IRealtimeNotifier e do PushDeliveryService: best-effort, só log).
    /// </summary>
    private async Task SaveAndPushAsync(
        IReadOnlyList<UserNotification> created,
        CancellationToken cancellationToken)
    {
        if (created.Count == 0)
            return;
        notifications.AddRange(created);
        if (!await notifications.TrySaveChangesAsync(cancellationToken))
            return;
        // Uma contagem por conta da leva (o couponExpiring pode gerar
        // vários avisos da mesma conta de uma vez; todos levam o
        // contador final, já atualizado).
        foreach (var byUser in created.GroupBy(n => n.UserId))
        {
            var unreadCount = await notifications.CountUnreadAsync(
                byUser.Key, cancellationToken);
            foreach (var notification in byUser)
                await realtime.NotifyNotificationCreatedAsync(
                    byUser.Key,
                    new NotificationCreatedPayload(
                        notification.Id, notification.Category,
                        notification.Title, unreadCount),
                    cancellationToken);
        }
        // Mesmo aviso, canal do celular (Web Push): desligado sem
        // VAPID e sem assinatura é no-op; 404/410 limpa a assinatura.
        await pushDelivery.DeliverAsync(created, cancellationToken);
    }

    // ----- preguiçoso: cupom vencendo + retenção -----

    /// <summary>
    /// Antes de listar/contar: gera os couponExpiring que faltam e aplica
    /// a retenção. Idempotente (dedupe por claim + índice único) e sem
    /// quebrar a listagem se outra chamada gerar o mesmo aviso ao mesmo
    /// tempo — o TrySaveChanges absorve a colisão de dedupe.
    /// </summary>
    private async Task PrepareAsync(User user, CancellationToken cancellationToken)
    {
        var now = NowUtc();
        if (user.NotifyCoupons)
            await GenerateExpiringCouponNoticesAsync(user.Id, now, cancellationToken);
        if (user.NotifyReservations)
            await GenerateStudioReminderNoticesAsync(user.Id, now, cancellationToken);
        await ApplyRetentionAsync(user.Id, now, cancellationToken);
    }

    private async Task GenerateExpiringCouponNoticesAsync(Guid userId, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var claims = await notifications.ListExpiringClaimsAsync(
            userId, nowUtc, nowUtc + CouponExpiringWindow, cancellationToken);
        if (claims.Count == 0)
            return;
        var existing = (await notifications.ListExistingDedupeKeysAsync(
                userId, claims.Select(c => CouponExpiringDedupeKey(c.Id)).ToList(),
                cancellationToken))
            .ToHashSet();
        var fresh = claims
            .Where(c => !existing.Contains(CouponExpiringDedupeKey(c.Id)))
            .ToList();
        if (fresh.Count == 0)
            return;
        await SaveAndPushAsync(fresh.Select(claim => UserNotification.Create(
            userId, TypeCouponExpiring, CategoryCoupons,
            "Seu cupom está vencendo",
            $"\"{claim.Campaign!.Title}\" em {claim.ParkingLot!.Name} vence " +
            $"{FormatExpiry(claim.Campaign.EndsAtUtc)}. Use antes que expire!",
            "/meus-cupons", claim.ParkingLotId,
            CouponExpiringDedupeKey(claim.Id), nowUtc)).ToList(),
            cancellationToken);
    }

    /// <summary>
    /// Lembrete preguiçoso de agendamento de estúdio confirmado que
    /// começa nas próximas 24 horas (reservationReminder): nasce ao
    /// listar/contar avisos — o polling do sino é quem dispara, sem
    /// job em segundo plano, no mesmo desenho do couponExpiring.
    /// Dedupe por reserva + horário de início: remarcar gera lembrete
    /// novo para o horário novo; listar de novo não duplica. Limite
    /// honesto: quem não abre o app nem tem push ativo só vê o
    /// lembrete quando voltar (documentado no README).
    /// </summary>
    private async Task GenerateStudioReminderNoticesAsync(Guid userId,
        DateTime nowUtc, CancellationToken cancellationToken)
    {
        var upcoming = await reservations
            .ListConfirmedStudioStartingBetweenAsync(
                userId, nowUtc, nowUtc + StudioReminderWindow,
                cancellationToken);
        if (upcoming.Count == 0)
            return;
        var existing = (await notifications.ListExistingDedupeKeysAsync(
                userId, upcoming.Select(ReminderDedupeKey).ToList(),
                cancellationToken))
            .ToHashSet();
        var fresh = upcoming
            .Where(r => !existing.Contains(ReminderDedupeKey(r)))
            .ToList();
        if (fresh.Count == 0)
            return;
        await SaveAndPushAsync(fresh.Select(reservation =>
            UserNotification.Create(
                userId, TypeReservationReminder, CategoryReservations,
                $"Lembrete: {reservation.ServiceName} em " +
                $"{reservation.ParkingLot!.Name}",
                $"Seu agendamento de {reservation.ServiceName} com " +
                $"{reservation.ProfessionalName} em " +
                $"{reservation.ParkingLot!.Name} é " +
                $"{FormatWhen(reservation.StartsAtUtc)} " +
                $"({reservation.DurationMinutes} min)." +
                StudioTotalSuffix(reservation) + " Te esperamos!",
                "/minhas-reservas", reservation.ParkingLotId,
                ReminderDedupeKey(reservation), nowUtc)).ToList(),
            cancellationToken);
    }

    private static string ReminderDedupeKey(Reservation reservation) =>
        $"reservationReminder:{reservation.Id}:{reservation.StartsAtUtc.Ticks}";

    private async Task ApplyRetentionAsync(Guid userId, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            await notifications.DeleteReadOlderThanAsync(
                userId, nowUtc - ReadRetention, cancellationToken);
            await notifications.TrimToLatestAsync(
                userId, MaxKeptPerUser, cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Retenção é faxina preguiçosa: se falhar agora, a próxima
            // listagem tenta de novo — nunca quebra a central por isso.
        }
    }

    private static string CouponNewDedupeKey(Guid campaignId) =>
        $"couponNew:{campaignId}";

    private static string PlaceEventNewDedupeKey(Guid eventId) =>
        $"placeEventNew:{eventId}";

    private static string CouponExpiringDedupeKey(Guid claimId) =>
        $"couponExpiring:{claimId}";

    internal static string PointsEarnedDedupeKey(Guid claimId) =>
        $"pointsEarned:{claimId}";

    private static string FormatExpiry(DateTime endsAtUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(endsAtUtc, DateTimeKind.Utc), SaoPauloTimeZone);
        return "em " + local.ToString("dd/MM 'às' HH:mm", CultureInfo.InvariantCulture);
    }

    private static NotificationResponse ToResponse(UserNotification notification) => new(
        notification.Id, notification.Type, notification.Category,
        notification.Title, notification.Body, notification.LinkUrl,
        notification.PlaceId,
        AsUtc(notification.CreatedAtUtc), AsUtc(notification.ReadAtUtc),
        notification.ReadAtUtc is not null);

    private async Task<User> GetUserOrThrowAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await users.GetByIdAsync(userId, cancellationToken)
        ?? throw new InvalidCredentialsException(
            "Sua sessão não é mais válida. Entre novamente.");

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private static DateTime? AsUtc(DateTime? value) =>
        value is { } date ? AsUtc(date) : null;

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
