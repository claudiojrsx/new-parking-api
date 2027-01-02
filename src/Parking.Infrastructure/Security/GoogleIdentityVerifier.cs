using Google.Apis.Auth;
using Microsoft.Extensions.Logging;
using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Security;

/// <summary>Valida o ID token do Google com a biblioteca oficial
/// (assinatura, emissor, validade e audiência = nosso Client ID).
/// Só aceita e-mail verificado pelo Google — é isso que permite vincular
/// com segurança a uma conta existente de mesmo e-mail.</summary>
public class GoogleIdentityVerifier(
    GoogleAuthOptions options,
    ILogger<GoogleIdentityVerifier> logger) : IGoogleIdentityVerifier
{
    public async Task<GoogleIdentity?> VerifyAsync(string idToken,
        CancellationToken cancellationToken = default)
    {
        if (!options.IsConfigured || string.IsNullOrWhiteSpace(idToken))
            return null;
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken.Trim(),
                new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = [options.ClientId.Trim()],
                });
            if (payload is null || payload.EmailVerified != true
                || string.IsNullOrWhiteSpace(payload.Subject)
                || string.IsNullOrWhiteSpace(payload.Email))
                return null;
            var name = string.IsNullOrWhiteSpace(payload.Name)
                ? payload.Email.Split('@')[0]
                : payload.Name.Trim();
            if (name.Length > 120) name = name[..120];
            var picture = string.IsNullOrWhiteSpace(payload.Picture)
                || payload.Picture.Length > 500 ? null : payload.Picture.Trim();
            return new GoogleIdentity(payload.Subject.Trim(),
                payload.Email.Trim().ToLowerInvariant(), name, picture);
        }
        catch (Exception ex) when (ex is InvalidJwtException or ArgumentException)
        {
            logger.LogWarning("Login Google recusado: ID token inválido ({Tipo}).",
                ex.GetType().Name);
            return null;
        }
    }
}
