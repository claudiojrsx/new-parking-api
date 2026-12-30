using Microsoft.AspNetCore.SignalR;
using Parking.Application.Interfaces;

namespace Parking.Api.Realtime;

/// <summary>
/// Implementação SignalR do <see cref="IRealtimeNotifier"/>: empurra o
/// evento para o grupo privado da conta (todas as abas/aparelhos dela
/// conectados no /hubs/realtime). Vive na Api porque é onde o hub está;
/// a Application só conhece a interface, sem pacote SignalR.
///
/// Best-effort por contrato: quem chama já gravou a operação principal,
/// então falha aqui (cliente caiu no meio, hub indisponível) só vira log
/// — nunca lança, nunca desfaz nem bloqueia a ação. O log leva só o
/// nome do evento e o id da conta, sem payload nem dado pessoal.
/// </summary>
public class SignalRRealtimeNotifier(
    IHubContext<RealtimeHub> hub,
    ILogger<SignalRRealtimeNotifier> logger) : IRealtimeNotifier
{
    public Task NotifyNotificationCreatedAsync(Guid userId,
        NotificationCreatedPayload payload,
        CancellationToken cancellationToken = default) =>
        SendAsync(userId, RealtimeEvents.NotificationCreated, payload,
            cancellationToken);

    public Task NotifyReservationChangedAsync(Guid userId,
        ReservationChangedPayload payload,
        CancellationToken cancellationToken = default) =>
        SendAsync(userId, RealtimeEvents.ReservationChanged, payload,
            cancellationToken);

    public Task NotifyPointsChangedAsync(Guid userId,
        PointsChangedPayload payload,
        CancellationToken cancellationToken = default) =>
        SendAsync(userId, RealtimeEvents.PointsChanged, payload,
            cancellationToken);

    public Task NotifyMenuOrderChangedAsync(Guid userId,
        MenuOrderChangedPayload payload,
        CancellationToken cancellationToken = default) =>
        SendAsync(userId, RealtimeEvents.MenuOrderChanged, payload,
            cancellationToken);

    private async Task SendAsync(Guid userId, string eventName, object payload,
        CancellationToken cancellationToken)
    {
        try
        {
            await hub.Clients
                .Group(RealtimeGroups.ForUser(userId))
                .SendAsync(eventName, payload, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Requisição cancelada depois do commit (cliente HTTP caiu):
            // o push é best-effort e o dado já está gravado; a próxima
            // leitura da conta enxerga tudo.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Tempo real: falha ao enviar {EventName} para a conta " +
                "{UserId}; a operação principal já estava gravada e " +
                "não foi afetada.", eventName, userId);
        }
    }
}
