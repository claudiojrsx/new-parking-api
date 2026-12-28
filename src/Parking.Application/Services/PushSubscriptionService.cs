using System.Net;
using System.Security.Cryptography;
using System.Text;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Assinaturas de avisos push no celular (/me/push-subscriptions):
/// configuração para o front (chave pública VAPID), registro/upsert da
/// assinatura do aparelho e remoção idempotente.
///
/// Regras:
/// - Tudo só da própria conta (id do JWT); conta excluída com token
///   antigo é 401, como no resto do /me.
/// - Upsert por endpoint: o mesmo endpoint registrado de novo atualiza
///   chaves/user-agent/último uso; se era de outra conta, passa a ser
///   da conta atual (troca de conta no mesmo aparelho não vaza aviso
///   da conta anterior).
/// - Remover só remove se for da conta atual; de outra conta (ou
///   inexistente) é 204 do mesmo jeito, sem confirmar existência.
/// - Registrar com o push desligado no servidor (sem VAPID) também é
///   204: a assinatura fica guardada e passa a valer quando as chaves
///   forem configuradas com a mesma chave pública com que o navegador
///   assinou. Na prática o front só assina quando config enabled=true.
/// - Teto de aparelhos por conta: acima dele, as assinaturas mais
///   antigas (por último uso) são apagadas no registro — endpoint
///   rotacionado pelo navegador não acumula lixo nem vira vetor de
///   envio em massa.
///
/// Validação (400 { error } em português): endpoint https absoluto sem
/// credencial embutida e sem host local/privado (o servidor vai fazer
/// POST nesse endereço ao enviar push — endpoint interno seria SSRF),
/// p256dh como ponto P-256 não comprimido (65 bytes, 0x04) e auth com
/// tamanho sensato, tudo em base64url como o navegador entrega.
/// </summary>
public class PushSubscriptionService(
    IPushSubscriptionRepository subscriptions,
    IUserRepository users,
    IPushNotificationSender pushSender,
    TimeProvider timeProvider)
{
    /// <summary>Máximo de assinaturas (aparelhos) por conta; acima, apaga as mais antigas.</summary>
    public const int MaxSubscriptionsPerUser = 20;

    /// <summary>Configuração para o front assinar: enabled + chave pública VAPID (ou null).</summary>
    public async Task<PushConfigResponse> GetConfigAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        return new PushConfigResponse(pushSender.IsEnabled, pushSender.PublicKey);
    }

    /// <summary>Registra/atualiza a assinatura do aparelho (upsert por endpoint). 204 no controller.</summary>
    public async Task RegisterAsync(Guid userId,
        RegisterPushSubscriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var endpoint = ValidateEndpoint(request.Endpoint);
        var p256dh = ValidateP256dh(request.Keys?.P256dh);
        var auth = ValidateAuth(request.Keys?.Auth);
        var userAgent = NormalizeUserAgent(request.UserAgent);
        var endpointHash = EndpointHash(endpoint);
        var now = NowUtc();

        var existing = await subscriptions.GetByEndpointHashAsync(
            endpointHash, cancellationToken);
        if (existing is not null)
        {
            existing.Reassign(userId, p256dh, auth, userAgent, now);
            await subscriptions.SaveChangesAsync(cancellationToken);
        }
        else
        {
            subscriptions.Add(PushSubscription.Create(
                userId, endpoint, endpointHash, p256dh, auth, userAgent, now));
            if (!await subscriptions.TrySaveChangesAsync(cancellationToken))
            {
                // Corrida: outro registro do mesmo endpoint gravou entre
                // a leitura e a escrita. Relê a linha vencedora e aplica
                // o upsert nela (dono passa a ser esta conta).
                var winner = await subscriptions.GetByEndpointHashAsync(
                    endpointHash, cancellationToken);
                if (winner is not null)
                {
                    winner.Reassign(userId, p256dh, auth, userAgent, now);
                    await subscriptions.SaveChangesAsync(cancellationToken);
                }
            }
        }

        await PruneOldestAsync(userId, endpointHash, cancellationToken);
    }

    /// <summary>
    /// Remove a assinatura do aparelho, idempotente: só apaga se for da
    /// conta atual; endpoint de outra conta/inexistente também é
    /// sucesso, sem vazar existência. Endpoint ausente/vazio é 400.
    /// </summary>
    public async Task RemoveAsync(Guid userId,
        RemovePushSubscriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var endpoint = request.Endpoint?.Trim() ?? string.Empty;
        if (endpoint.Length == 0
            || endpoint.Length > PushSubscription.MaxEndpointLength)
            throw new ValidationException(
                "Informe o endpoint da assinatura push para remover.");
        var existing = await subscriptions.GetByEndpointHashAsync(
            EndpointHash(endpoint), cancellationToken);
        if (existing is null || existing.UserId != userId)
            return;
        subscriptions.Remove(existing);
        await subscriptions.SaveChangesAsync(cancellationToken);
    }

    /// <summary>SHA-256 hex do endpoint: chave única/busca da assinatura.</summary>
    public static string EndpointHash(string endpoint) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint.Trim())))
            .ToLowerInvariant();

    // ----- validação -----

    private static string ValidateEndpoint(string? endpoint)
    {
        var value = endpoint?.Trim() ?? string.Empty;
        if (value.Length == 0)
            throw new ValidationException(
                "Informe o endpoint da assinatura push.");
        if (value.Length > PushSubscription.MaxEndpointLength)
            throw new ValidationException(
                "O endpoint da assinatura push é longo demais.");
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo))
            throw new ValidationException(
                "O endpoint da assinatura push precisa ser uma URL https válida.");
        if (IsLocalOrPrivateHost(uri.Host))
            throw new ValidationException(
                "O endpoint da assinatura push precisa ser o endereço público " +
                "do serviço de push do navegador.");
        return value;
    }

    /// <summary>
    /// Host local/privado não é push service de verdade e viraria SSRF
    /// no envio (o servidor faz POST no endpoint). Nome público que
    /// resolve para IP privado (DNS rebinding) continua risco residual
    /// conhecido — o remetente não segue redirect e o payload vai
    /// criptografado, sem dado útil para um destino interno.
    /// </summary>
    private static bool IsLocalOrPrivateHost(string host)
    {
        var normalized = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (normalized is "localhost" || normalized.EndsWith(".localhost")
            || normalized.EndsWith(".local") || normalized.EndsWith(".internal"))
            return true;
        if (!IPAddress.TryParse(normalized, out var ip))
            return false;
        if (IPAddress.IsLoopback(ip))
            return true;
        var bytes = ip.GetAddressBytes();
        return ip.AddressFamily switch
        {
            System.Net.Sockets.AddressFamily.InterNetwork =>
                bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254) // link-local
                || bytes[0] == 0,
            System.Net.Sockets.AddressFamily.InterNetworkV6 =>
                ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal
                || (bytes[0] & 0xfe) == 0xfc, // fc00::/7 unique-local
            _ => true,
        };
    }

    private static string ValidateP256dh(string? p256dh)
    {
        var value = p256dh?.Trim() ?? string.Empty;
        var decoded = Base64Url.TryDecode(value);
        // Ponto P-256 não comprimido: 0x04 + X(32) + Y(32) = 65 bytes.
        if (decoded is not { Length: 65 } || decoded[0] != 0x04)
            throw new ValidationException(
                "A chave p256dh da assinatura push é inválida.");
        return value;
    }

    private static string ValidateAuth(string? auth)
    {
        var value = auth?.Trim() ?? string.Empty;
        var decoded = Base64Url.TryDecode(value);
        // O navegador gera 16 bytes; faixa tolerante sem aceitar lixo.
        if (decoded is null || decoded.Length is < 12 or > 64)
            throw new ValidationException(
                "A chave auth da assinatura push é inválida.");
        return value;
    }

    private static string? NormalizeUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            return null;
        // Sem caracteres de controle (log/exportação limpos) e com teto.
        var cleaned = new string(userAgent.Trim()
            .Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        if (cleaned.Length == 0)
            return null;
        return cleaned.Length <= PushSubscription.MaxUserAgentLength
            ? cleaned
            : cleaned[..PushSubscription.MaxUserAgentLength];
    }

    /// <summary>
    /// Teto de aparelhos por conta: apaga as assinaturas mais antigas
    /// (menor último uso) além do teto, nunca a que acabou de registrar.
    /// </summary>
    private async Task PruneOldestAsync(Guid userId, string keepEndpointHash,
        CancellationToken cancellationToken)
    {
        var mine = await subscriptions.ListByUserAsync(userId, cancellationToken);
        if (mine.Count <= MaxSubscriptionsPerUser)
            return;
        var excess = mine
            .Where(s => s.EndpointHash != keepEndpointHash)
            .OrderBy(s => s.LastUsedAtUtc)
            .ThenBy(s => s.CreatedAtUtc)
            .Take(mine.Count - MaxSubscriptionsPerUser)
            .ToList();
        if (excess.Count == 0)
            return;
        subscriptions.RemoveRange(excess);
        await subscriptions.SaveChangesAsync(cancellationToken);
    }

    private async Task<User> GetUserOrThrowAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await users.GetByIdAsync(userId, cancellationToken)
        ?? throw new InvalidCredentialsException(
            "Sua sessão não é mais válida. Entre novamente.");

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
