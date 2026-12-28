using Parking.Domain.Entities;

namespace Parking.Application.Interfaces;

/// <summary>
/// Payload JSON entregue ao push service (criptografado ponta a ponta
/// para o navegador; o service worker do front lê e mostra a
/// notificação). Contrato com o front — campos em camelCase:
/// { title, body, url, notificationId, category, tag }. url é rota
/// interna do front (a mesma linkUrl do aviso da central, ex.:
/// "/local/{id}", "/minhas-reservas"); tag agrupa/substitui a
/// notificação no aparelho (uma por aviso: "mare-{notificationId}").
/// </summary>
public record PushNotificationPayload(
    string Title,
    string Body,
    string Url,
    string NotificationId,
    string Category,
    string Tag);

/// <summary>
/// Destino de um envio push: os dados da assinatura de que o remetente
/// precisa, desacoplados da entidade rastreada (o envio roda em
/// paralelo sem tocar no DbContext).
/// </summary>
public record PushSubscriptionTarget(
    Guid Id,
    Guid UserId,
    string Endpoint,
    string P256dh,
    string Auth);

/// <summary>Resultado de um envio push para uma assinatura.</summary>
public enum PushSendOutcome
{
    /// <summary>Push service aceitou (2xx).</summary>
    Delivered,

    /// <summary>
    /// Assinatura morta (404/410 do push service: desinstalou, revogou
    /// a permissão, endpoint expirou) — quem chama apaga a assinatura.
    /// </summary>
    Gone,

    /// <summary>
    /// Falha transitória ou de configuração (rede, timeout, 429, 5xx,
    /// chave recusada): mantém a assinatura e segue — a central de
    /// avisos continua sendo a fonte da verdade.
    /// </summary>
    Failed,
}

/// <summary>
/// Remetente Web Push (VAPID) da Maré. A interface vive na Application
/// sem depender de biblioteca de push; a implementação
/// (Parking.Infrastructure/Push) usa Lib.Net.Http.WebPush com
/// criptografia aes128gcm. Nos testes, um stub substitui esta
/// interface — nenhum envio real sai da máquina de teste.
///
/// Contrato de quem implementa: best-effort — nunca lança (falha vira
/// <see cref="PushSendOutcome.Failed"/> com log sem endpoint completo,
/// sem chaves e sem payload), timeout curto por envio e
/// <see cref="IsEnabled"/> false quando o servidor está sem chaves
/// VAPID (aí nenhum envio é tentado). Contrato de quem chama: só
/// depois do commit do aviso, respeitando a preferência de categoria
/// que já barrou a geração do aviso (sem duplicar a regra aqui).
/// </summary>
public interface IPushNotificationSender
{
    /// <summary>True quando há par VAPID válido configurado no servidor.</summary>
    bool IsEnabled { get; }

    /// <summary>Chave pública VAPID (base64url) para o front assinar; null se desligado.</summary>
    string? PublicKey { get; }

    /// <summary>Envia um aviso para uma assinatura. Nunca lança.</summary>
    Task<PushSendOutcome> SendAsync(PushSubscriptionTarget target,
        PushNotificationPayload payload,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Assinaturas push (tabela PushSubscriptions): busca pelo hash do
/// endpoint (upsert/remover), lista por conta (envio e exportação) e
/// remoção. A regra de validação e de troca de dono fica no
/// PushSubscriptionService/PushDeliveryService; aqui é só acesso a
/// dados, no mesmo desenho dos outros repositórios.
/// </summary>
public interface IPushSubscriptionRepository
{
    /// <summary>Assinatura pelo hash do endpoint (tracked), de qualquer conta; null se não existe.</summary>
    Task<PushSubscription?> GetByEndpointHashAsync(string endpointHash,
        CancellationToken cancellationToken = default);

    /// <summary>Assinaturas da conta, recentes primeiro (envio, exportação, teto por conta).</summary>
    Task<IReadOnlyList<PushSubscription>> ListByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    void Add(PushSubscription subscription);

    void Remove(PushSubscription subscription);

    void RemoveRange(IEnumerable<PushSubscription> subscriptions);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// SaveChanges que devolve false (limpando o tracker) quando o
    /// índice único do endpoint barra a gravação — corrida de dois
    /// registros simultâneos do mesmo endpoint: quem chama relê e
    /// atualiza a linha que venceu. Outros erros continuam lançando.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken = default);
}
