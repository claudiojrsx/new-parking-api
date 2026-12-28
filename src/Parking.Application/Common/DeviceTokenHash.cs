using System.Security.Cryptography;
using System.Text;

namespace Parking.Application.Common;

/// <summary>
/// Token do aparelho (favoritos/cupons/avaliações sem login): o front gera
/// um valor aleatório, guarda no aparelho e o envia nas escritas; o
/// servidor grava só o hash SHA-256 dele — nunca o token, nunca IP ou
/// user-agent. É o mesmo hash para cupom e avaliação, então o merge no
/// login (POST /me/coupons/merge e /me/reviews/merge) acha os registros
/// do aparelho por este hash.
/// </summary>
public static class DeviceTokenHash
{
    /// <summary>Hash do token, ou 400 em português se o token vier inválido.</summary>
    public static string Hash(string? deviceToken, string invalidMessage)
    {
        var token = deviceToken?.Trim() ?? string.Empty;
        if (token.Length < 16 || token.Length > 200)
            throw new ValidationException(invalidMessage);
        return Compute(token);
    }

    /// <summary>
    /// Hash do token se ele for válido; null se ausente/inválido. Usado
    /// nos endpoints públicos com login opcional: logado, o token do
    /// aparelho é dispensável (a conta identifica a pessoa).
    /// </summary>
    public static string? TryHash(string? deviceToken)
    {
        var token = deviceToken?.Trim() ?? string.Empty;
        return token.Length is < 16 or > 200 ? null : Compute(token);
    }

    /// <summary>
    /// Hash de um valor aleatório novo, que ninguém conhece: preenche a
    /// coluna do token quando a escrita foi feita só com a conta (sem
    /// token de aparelho) e quando uma avaliação é anonimizada na
    /// exclusão de conta (o aparelho antigo perde o vínculo de vez).
    /// </summary>
    public static string Random() =>
        Compute(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    private static string Compute(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))
            .ToLowerInvariant();
}
