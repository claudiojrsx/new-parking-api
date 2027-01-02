namespace Parking.Application.Interfaces;

/// <summary>Login com Google (Google Identity Services). ClientId é público
/// no navegador, mas fica só na configuração do servidor
/// (GoogleAuth:ClientId / GoogleAuth__ClientId no Render) para ligar/desligar
/// sem rebuild do front. Vazio = botão não aparece e endpoint recusa.</summary>
public class GoogleAuthOptions
{
    public const string SectionName = "GoogleAuth";
    public string ClientId { get; set; } = string.Empty;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId);
}

public record GoogleIdentity(string Subject, string Email, string Name, string? PictureUrl);

public interface IGoogleIdentityVerifier
{
    Task<GoogleIdentity?> VerifyAsync(string idToken, CancellationToken cancellationToken = default);
}
