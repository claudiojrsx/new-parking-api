namespace Parking.Application.Dtos;

// Avisos push no celular (Web Push/VAPID), rotas /me/push-subscriptions:
// o front pergunta a configuração (chave pública VAPID), assina no
// navegador (pushManager.subscribe) e registra a assinatura aqui; ao
// desligar os avisos no aparelho, remove pelo endpoint. Contrato fixo
// com o front — não renomear campos sem avisar.

/// <summary>
/// Configuração push para o front: enabled=false (e publicKey null)
/// quando o servidor está sem chaves VAPID — o front esconde a opção de
/// avisos no celular e nada quebra. publicKey é a chave pública VAPID
/// em base64url, para o applicationServerKey do subscribe.
/// </summary>
public record PushConfigResponse(bool Enabled, string? PublicKey);

/// <summary>Chaves de criptografia da assinatura, como o navegador entrega (base64url).</summary>
public record PushSubscriptionKeysRequest(string? P256dh, string? Auth);

/// <summary>
/// Registrar (upsert) a assinatura push do aparelho:
/// { endpoint, keys: { p256dh, auth }, userAgent? }. Endpoint já
/// registrado por outra conta passa a ser da conta atual (troca de
/// conta no mesmo aparelho não vaza aviso). Resposta 204.
/// </summary>
public record RegisterPushSubscriptionRequest(
    string? Endpoint,
    PushSubscriptionKeysRequest? Keys,
    string? UserAgent = null);

/// <summary>
/// Remover a assinatura push do aparelho: { endpoint }. Idempotente
/// (204 sempre que o endpoint vier preenchido); assinatura de outra
/// conta não é removida nem tem a existência confirmada.
/// </summary>
public record RemovePushSubscriptionRequest(string? Endpoint);
