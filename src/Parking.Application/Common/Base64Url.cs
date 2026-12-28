namespace Parking.Application.Common;

/// <summary>
/// Base64url (RFC 4648 §5, sem padding) das chaves Web Push/VAPID: o
/// navegador entrega p256dh/auth e a chave pública VAPID nesse formato.
/// A decodificação aceita também o alfabeto padrão (+/) e padding, por
/// tolerância com clientes diferentes; o que vale é o conteúdo
/// decodificado (tamanho/formato conferidos por quem chama).
/// </summary>
public static class Base64Url
{
    /// <summary>Bytes decodificados, ou null se o texto não for base64/base64url válido.</summary>
    public static byte[]? TryDecode(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
            return null;
        // Só alfabeto base64/base64url e padding no fim: qualquer outro
        // caractere (espaço no meio, etc.) invalida em vez de ser ignorado.
        foreach (var ch in text)
        {
            var valid = ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z'
                or >= '0' and <= '9' or '-' or '_' or '+' or '/' or '=';
            if (!valid)
                return null;
        }
        var normalized = text.Replace('-', '+').Replace('_', '/');
        var padding = normalized.Length % 4;
        if (padding == 1)
            return null; // comprimento impossível em base64
        if (padding > 0)
            normalized = normalized.PadRight(normalized.Length + (4 - padding), '=');
        try
        {
            return Convert.FromBase64String(normalized);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Codifica em base64url sem padding (formato das chaves VAPID/push).</summary>
    public static string Encode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=')
            .Replace('+', '-').Replace('/', '_');
}
