namespace Parking.Domain.Entities;

/// <summary>Dono de estacionamento cadastrado na plataforma.</summary>
public class User
{
    private User() { } // EF Core

    private User(string name, string email, string passwordHash)
    {
        Id = Guid.NewGuid();
        Name = name;
        Email = email;
        PasswordHash = passwordHash;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    public ICollection<ParkingLot> ParkingLots { get; private set; } = new List<ParkingLot>();
    public ICollection<PasswordResetToken> PasswordResetTokens { get; private set; } =
        new List<PasswordResetToken>();

    /// <summary>Troca o hash da senha (fluxo "esqueci minha senha").</summary>
    public void ChangePassword(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new Exceptions.DomainException("Hash de senha é obrigatório.");

        PasswordHash = passwordHash;
    }

    public static User Create(string name, string email, string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new Exceptions.DomainException("Nome é obrigatório.");
        if (string.IsNullOrWhiteSpace(email))
            throw new Exceptions.DomainException("E-mail é obrigatório.");
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new Exceptions.DomainException("Hash de senha é obrigatório.");

        return new User(name.Trim(), email.Trim().ToLowerInvariant(), passwordHash);
    }
}
