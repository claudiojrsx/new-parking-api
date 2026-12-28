using Microsoft.Extensions.Logging;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Entrega Web Push dos avisos da central: logo depois que o aviso foi
/// gravado (mesmo ponto pós-commit do SignalR, em
/// NotificationService.SaveAndPushAsync), envia o mesmo aviso para
/// todas as assinaturas push da conta dona dele — app fechado incluso.
///
/// Best-effort por desenho: push desligado no servidor (sem VAPID),
/// conta sem assinatura, falha de rede/timeout ou push service fora do
/// ar nunca desfazem nem quebram a operação principal — a central de
/// avisos continua sendo a fonte da verdade e o sino/SignalR seguem
/// como sempre. A preferência por categoria NÃO é reconferida aqui: ela
/// já barrou a geração do aviso (categoria desligada não gera aviso,
/// logo não gera push) e duplicar a regra só criaria divergência.
///
/// Assinatura respondida 404/410 pelo push service é apagada (aparelho
/// desinstalou/revogou); entrega com sucesso marca o último uso.
/// Envios em paralelo com teto sensato; o DbContext só é tocado antes
/// (leitura) e depois (limpeza/toque) da leva, nunca durante o envio.
/// Log só com contagens e id da conta — nunca endpoint, chaves ou
/// título/corpo do aviso.
/// </summary>
public class PushDeliveryService(
    IPushSubscriptionRepository subscriptions,
    IPushNotificationSender pushSender,
    TimeProvider timeProvider,
    ILogger<PushDeliveryService> logger)
{
    /// <summary>Envios simultâneos no máximo (leva de uma conta ou de várias).</summary>
    private const int MaxParallelSends = 8;

    /// <summary>
    /// Envia push de cada aviso recém-gravado para as assinaturas da
    /// conta dona dele. Nunca lança.
    /// </summary>
    public async Task DeliverAsync(IReadOnlyList<UserNotification> notifications,
        CancellationToken cancellationToken = default)
    {
        if (notifications.Count == 0 || !pushSender.IsEnabled)
            return;
        try
        {
            // Uma leitura de assinaturas por conta da leva (a geração em
            // lote pode criar vários avisos da mesma conta de uma vez).
            var targetsByUser = new Dictionary<Guid, IReadOnlyList<PushSubscription>>();
            foreach (var userId in notifications.Select(n => n.UserId).Distinct())
                targetsByUser[userId] = await subscriptions.ListByUserAsync(
                    userId, cancellationToken);

            var jobs = notifications
                .SelectMany(notification => targetsByUser[notification.UserId]
                    .Select(subscription => (Notification: notification,
                        Subscription: subscription)))
                .ToList();
            if (jobs.Count == 0)
                return;

            var outcomes = new PushSendOutcome[jobs.Count];
            await Parallel.ForEachAsync(
                Enumerable.Range(0, jobs.Count),
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = MaxParallelSends,
                    CancellationToken = cancellationToken,
                },
                async (index, token) =>
                {
                    var (notification, subscription) = jobs[index];
                    outcomes[index] = await pushSender.SendAsync(
                        new PushSubscriptionTarget(subscription.Id,
                            subscription.UserId, subscription.Endpoint,
                            subscription.P256dh, subscription.Auth),
                        ToPayload(notification), token);
                });

            // Limpeza/toque numa gravação só: 404/410 apaga a assinatura
            // (uma vez, mesmo se vários avisos da leva bateram nela) e
            // sucesso marca o último uso das que entregaram.
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var goneIds = new HashSet<Guid>();
            var deliveredIds = new HashSet<Guid>();
            for (var i = 0; i < jobs.Count; i++)
            {
                if (outcomes[i] == PushSendOutcome.Gone)
                    goneIds.Add(jobs[i].Subscription.Id);
                else if (outcomes[i] == PushSendOutcome.Delivered)
                    deliveredIds.Add(jobs[i].Subscription.Id);
            }
            var touched = false;
            foreach (var subscription in targetsByUser.Values
                         .SelectMany(list => list).DistinctBy(s => s.Id))
            {
                if (goneIds.Contains(subscription.Id))
                {
                    subscriptions.Remove(subscription);
                    touched = true;
                }
                else if (deliveredIds.Contains(subscription.Id))
                {
                    subscription.Touch(now);
                    touched = true;
                }
            }
            if (touched)
                await subscriptions.SaveChangesAsync(cancellationToken);

            var delivered = outcomes.Count(o => o == PushSendOutcome.Delivered);
            var failed = outcomes.Count(o => o == PushSendOutcome.Failed);
            if (failed > 0 || goneIds.Count > 0)
                logger.LogInformation(
                    "Web Push: {Delivered} entrega(s), {Failed} falha(s) e " +
                    "{Gone} assinatura(s) morta(s) removida(s) numa leva de " +
                    "{Notifications} aviso(s).",
                    delivered, failed, goneIds.Count, notifications.Count);
        }
        catch (OperationCanceledException)
        {
            // Requisição cancelada depois do commit: o aviso já está
            // gravado na central; push é best-effort.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Web Push: falha inesperada ao entregar leva de {Count} " +
                "aviso(s); os avisos já estavam gravados na central e a " +
                "operação principal não foi afetada.", notifications.Count);
        }
    }

    /// <summary>
    /// Payload do push a partir do aviso gravado: título/corpo iguais
    /// aos da central e url = rota interna do aviso (linkUrl), com
    /// /avisos de reserva se algo vier fora do padrão.
    /// </summary>
    private static PushNotificationPayload ToPayload(UserNotification notification) => new(
        notification.Title,
        notification.Body,
        notification.LinkUrl.StartsWith('/') ? notification.LinkUrl : "/avisos",
        notification.Id.ToString(),
        notification.Category,
        $"mare-{notification.Id}");
}
