namespace Parking.Application.Interfaces;

/// <summary>
/// Tempo real da Maré (SignalR): nomes dos eventos que o servidor empurra
/// para a conta logada. Contrato com o front — não renomear sem avisar:
/// o cliente escuta exatamente estes nomes no hub /hubs/realtime.
/// </summary>
public static class RealtimeEvents
{
    /// <summary>Aviso novo na central de alertas (todas as categorias).</summary>
    public const string NotificationCreated = "notificationCreated";

    /// <summary>Reserva criada ou com status mudado (visitante e dono).</summary>
    public const string ReservationChanged = "reservationChanged";

    /// <summary>Saldo de pontos mudou (ganhou ou gastou).</summary>
    public const string PointsChanged = "pointsChanged";

    /// <summary>Pedido da comanda digital criado ou com status mudado (cliente e dono).</summary>
    public const string MenuOrderChanged = "menuOrderChanged";
}

/// <summary>
/// Payload de <see cref="RealtimeEvents.NotificationCreated"/>: mínimo
/// para o front atualizar o badge e, se quiser, mostrar um toast — o
/// aviso completo continua vindo de GET /me/notifications. Serializado
/// em camelCase: { notificationId, category, title, unreadCount }, com
/// unreadCount já contando o aviso novo.
/// </summary>
public record NotificationCreatedPayload(
    Guid NotificationId,
    string Category,
    string Title,
    int UnreadCount);

/// <summary>
/// Payload de <see cref="RealtimeEvents.ReservationChanged"/>:
/// { reservationId, placeId, status } em camelCase. status é o código
/// de sempre da reserva (pending, confirmed, rejected, cancelled,
/// completed, noShow, expired). O front recarrega a lista dele
/// (/minhas-reservas ou /meus-locais/{id}/reservas) ao receber.
/// </summary>
public record ReservationChangedPayload(
    Guid ReservationId,
    Guid PlaceId,
    string Status);

/// <summary>
/// Payload de <see cref="RealtimeEvents.PointsChanged"/>:
/// { balance } em camelCase, o saldo novo já gravado (+10 ao validar
/// cupom vinculado; débito ao trocar recompensa).
/// </summary>
public record PointsChangedPayload(int Balance);

/// <summary>
/// Payload de <see cref="RealtimeEvents.MenuOrderChanged"/>:
/// { orderId, placeId, status } em camelCase. status é o código do
/// pedido da comanda (received, accepted, ready, delivered, rejected,
/// cancelled). O front recarrega a lista dele (fila do dono ou meus
/// pedidos) ao receber.
/// </summary>
public record MenuOrderChangedPayload(
    Guid OrderId,
    Guid PlaceId,
    string Status);

/// <summary>
/// Emissão de eventos de tempo real para UMA conta (todas as conexões
/// dela: abas/aparelhos). A interface vive na Application sem depender
/// de SignalR; a implementação (Parking.Api/Realtime) usa o hub
/// /hubs/realtime e o grupo privado da conta — nenhum cliente recebe
/// evento de outra conta.
///
/// Contrato de quem chama: emitir sempre DEPOIS do commit da operação
/// principal (aviso gravado, reserva decidida, saldo debitado/creditado).
/// Contrato de quem implementa: best-effort — falha de push nunca lança
/// nem desfaz/bloqueia a ação principal (registra em log sem dado
/// sensível e segue). Conta offline simplesmente não recebe; a fonte da
/// verdade continua sendo o banco (central de avisos, listas, saldo).
/// </summary>
public interface IRealtimeNotifier
{
    /// <summary>Aviso novo gravado na central da conta.</summary>
    Task NotifyNotificationCreatedAsync(Guid userId,
        NotificationCreatedPayload payload,
        CancellationToken cancellationToken = default);

    /// <summary>Reserva criada ou com status mudado, para um dos lados dela.</summary>
    Task NotifyReservationChangedAsync(Guid userId,
        ReservationChangedPayload payload,
        CancellationToken cancellationToken = default);

    /// <summary>Saldo de pontos novo da conta.</summary>
    Task NotifyPointsChangedAsync(Guid userId,
        PointsChangedPayload payload,
        CancellationToken cancellationToken = default);

    /// <summary>Pedido da comanda criado/mudado, para um dos lados dele.</summary>
    Task NotifyMenuOrderChangedAsync(Guid userId,
        MenuOrderChangedPayload payload,
        CancellationToken cancellationToken = default);
}
