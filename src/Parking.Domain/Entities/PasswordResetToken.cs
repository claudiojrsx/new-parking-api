using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Token de redefinição de senha ("esqueci minha senha").
///
/// O valor cru do token só existe no link enviado ao dono — no banco fica
/// apenas o hash SHA-256 (<see cref="TokenHash"/>), então um vazamento do
/// banco não entrega links utilizáveis. O token vale por 1 hora, é de uso
/// único (<see cref="UsedAt"/>) e um novo pedido invalida os anteriores
/// ainda não usados (<see cref="InvalidatedAt"/>).
/// </summary>
public class PasswordResetToken
{
    private PasswordResetToken() { } // EF Core

    private PasswordResetToken(Guid userId, string tokenHash, DateTime createdAt, DateTime expiresAt)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>Hash SHA-256 (hex) do token cru. O token cru nunca é gravado.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? UsedAt { get; private set; }
    public DateTime? InvalidatedAt { get; private set; }

    public User? User { get; private set; }

    public static PasswordResetToken Create(Guid userId, string tokenHash,
        DateTime createdAtUtc, DateTime expiresAtUtc)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new DomainException("Hash do token é obrigatório.");
        if (expiresAtUtc <= createdAtUtc)
            throw new DomainException("A expiração do token deve ser depois da criação.");

        return new PasswordResetToken(userId, tokenHash, createdAtUtc, expiresAtUtc);
    }

    /// <summary>Utilizável agora: não usado, não invalidado e dentro da validade.</summary>
    public bool IsUsable(DateTime nowUtc) =>
        UsedAt is null && InvalidatedAt is null && ExpiresAt > nowUtc;

    public void MarkUsed(DateTime nowUtc)
    {
        UsedAt ??= nowUtc;
    }

    /// <summary>Invalida sem uso (novo pedido ou senha trocada por outro token).</summary>
    public void Invalidate(DateTime nowUtc)
    {
        if (UsedAt is null)
            InvalidatedAt ??= nowUtc;
    }
}
