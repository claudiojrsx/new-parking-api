using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Assinatura de Web Push de um aparelho/navegador de uma conta: é o
/// endereço que o push service do navegador (FCM, Mozilla, Apple...)
/// deu para a Maré entregar avisos com o app fechado, mais as chaves
/// públicas de criptografia da assinatura (<see cref="P256dh"/> e
/// <see cref="Auth"/>, geradas pelo navegador — não são senha da conta
/// nem identificam a pessoa fora deste canal).
///
/// Um endpoint = uma assinatura no mundo inteiro (índice único pelo
/// <see cref="EndpointHash"/>): se outra conta entrar no mesmo aparelho
/// e registrar o mesmo endpoint, a linha passa a ser dela — aviso da
/// conta anterior nunca chega no aparelho de quem trocou de conta.
/// O hash SHA-256 do endpoint existe porque endpoint pode ser longo
/// demais para índice único no SQL Server (nvarchar tem teto de chave);
/// a busca/upsert é sempre pelo hash e o endpoint completo fica só na
/// coluna, nunca em log nem na exportação de dados.
///
/// Excluir a conta apaga as assinaturas em cascata (FK). Assinatura que
/// o push service responde 404/410 (aparelho desinstalou/revogou) é
/// apagada no envio — ver PushDeliveryService.
/// </summary>
public class PushSubscription
{
    private PushSubscription() { } // EF Core

    private PushSubscription(Guid userId, string endpoint, string endpointHash,
        string p256dh, string auth, string? userAgent, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Endpoint = endpoint;
        EndpointHash = endpointHash;
        P256dh = p256dh;
        Auth = auth;
        UserAgent = userAgent;
        CreatedAtUtc = nowUtc;
        LastUsedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>URL https do push service para este aparelho (nunca logar inteira).</summary>
    public string Endpoint { get; private set; } = string.Empty;

    /// <summary>SHA-256 hex (minúsculo) do endpoint: chave única e de busca.</summary>
    public string EndpointHash { get; private set; } = string.Empty;

    /// <summary>Chave pública P-256 do navegador (base64url, ponto não comprimido).</summary>
    public string P256dh { get; private set; } = string.Empty;

    /// <summary>Segredo de autenticação da assinatura (base64url).</summary>
    public string Auth { get; private set; } = string.Empty;

    /// <summary>User-agent resumido do aparelho (opcional, com teto), só para a pessoa reconhecer o aparelho.</summary>
    public string? UserAgent { get; private set; }

    /// <summary>Quando a assinatura foi registrada pela primeira vez (UTC).</summary>
    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>Último uso (UTC): registro/renovação ou entrega push com sucesso.</summary>
    public DateTime LastUsedAtUtc { get; private set; }

    public User? User { get; private set; }

    public const int MaxEndpointLength = 2048;
    public const int EndpointHashLength = 64;
    public const int MaxP256dhLength = 256;
    public const int MaxAuthLength = 128;
    public const int MaxUserAgentLength = 256;

    public static PushSubscription Create(Guid userId, string endpoint,
        string endpointHash, string p256dh, string auth, string? userAgent,
        DateTime nowUtc)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        ValidateFields(endpoint, endpointHash, p256dh, auth, userAgent);
        return new PushSubscription(userId, endpoint.Trim(), endpointHash,
            p256dh.Trim(), auth.Trim(), NormalizeUserAgent(userAgent),
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    /// <summary>
    /// Upsert do mesmo endpoint: a assinatura passa a ser da conta que
    /// acabou de registrar (troca de conta no mesmo aparelho), com as
    /// chaves e o user-agent mais recentes. A data de criação original
    /// fica; o último uso anda para agora.
    /// </summary>
    public void Reassign(Guid userId, string p256dh, string auth,
        string? userAgent, DateTime nowUtc)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        ValidateFields(Endpoint, EndpointHash, p256dh, auth, userAgent);
        UserId = userId;
        P256dh = p256dh.Trim();
        Auth = auth.Trim();
        UserAgent = NormalizeUserAgent(userAgent) ?? UserAgent;
        LastUsedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Entrega push com sucesso: marca o último uso.</summary>
    public void Touch(DateTime nowUtc) =>
        LastUsedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);

    private static string? NormalizeUserAgent(string? userAgent)
    {
        var trimmed = userAgent?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        return trimmed.Length <= MaxUserAgentLength
            ? trimmed
            : trimmed[..MaxUserAgentLength];
    }

    private static void ValidateFields(string endpoint, string endpointHash,
        string p256dh, string auth, string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(endpoint)
            || endpoint.Trim().Length > MaxEndpointLength)
            throw new DomainException("Endpoint da assinatura push inválido.");
        if (endpointHash is not { Length: EndpointHashLength })
            throw new DomainException("Hash do endpoint push inválido.");
        if (string.IsNullOrWhiteSpace(p256dh)
            || p256dh.Trim().Length > MaxP256dhLength)
            throw new DomainException("Chave p256dh da assinatura push inválida.");
        if (string.IsNullOrWhiteSpace(auth)
            || auth.Trim().Length > MaxAuthLength)
            throw new DomainException("Chave auth da assinatura push inválida.");
        // User-agent acima do teto é cortado, não recusado (NormalizeUserAgent).
        _ = userAgent;
    }
}
