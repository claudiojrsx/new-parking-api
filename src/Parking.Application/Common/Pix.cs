using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Parking.Application.Common;

/// <summary>
/// Pix MANUAL da comanda (sem PSP, sem webhook): validação leve da
/// chave do dono, máscara para exibição e geração do payload EMV/BR
/// Code "copia e cola" (padrão do Banco Central) a partir do snapshot
/// congelado no pedido/parte. A chave nunca vai para log nem para
/// mensagem de erro — erro aqui fala do formato, sem repetir o valor.
///
/// Validação da chave (leve, documentada — quem confirma de verdade é
/// o banco do cliente ao pagar; chave com formato válido mas de outra
/// pessoa o sistema não tem como saber):
/// - e-mail: formato simples algo@algo.dominio, até 77 caracteres;
/// - telefone: +55 + DDD + número (aceita "(13) 99214-0115" e
///   normaliza para +5513992140115; 10/11 dígitos puros NÃO são
///   telefone aqui — 11 dígitos puros são lidos como CPF);
/// - CPF: 11 dígitos (com ou sem pontuação), dígitos verificadores
///   conferidos;
/// - CNPJ: 14 dígitos numéricos (com ou sem pontuação), dígitos
///   verificadores conferidos (CNPJ alfanumérico não é aceito nesta
///   validação leve);
/// - aleatória: UUID no formato 8-4-4-4-12.
/// A chave guardada é a normalizada (telefone com +55, CPF/CNPJ só
/// dígitos, e-mail/aleatória como digitadas, aparadas).
/// </summary>
public static partial class PixKey
{
    /// <summary>
    /// Valida e normaliza a chave; null se o formato não casar com
    /// nenhum tipo conhecido (quem chama transforma em 400).
    /// </summary>
    public static string? TryNormalize(string? rawKey)
    {
        var key = rawKey?.Trim() ?? string.Empty;
        if (key.Length == 0 || key.Length > 77)
            return null;

        if (key.Contains('@'))
            return EmailRegex().IsMatch(key) ? key : null;

        if (Guid.TryParseExact(key, "D", out var random))
            return random.ToString("D");

        // Telefone: precisa do +55 ou da formatação com parênteses —
        // 11 dígitos puros são CPF (ambiguidade resolvida assim).
        var digits = new string(key.Where(char.IsAsciiDigit).ToArray());
        var looksLikePhone = key.StartsWith('+')
            || key.StartsWith('(');
        if (looksLikePhone)
        {
            if (digits.StartsWith("55", StringComparison.Ordinal)
                && digits.Length is 12 or 13)
                digits = digits[2..];
            return IsBrazilianPhone(digits) ? $"+55{digits}" : null;
        }

        if (digits.Length == 11
            && key.All(c => char.IsAsciiDigit(c) || c is '.' or '-' or '/'))
            return IsValidCpf(digits) ? digits : null;
        if (digits.Length == 14
            && key.All(c => char.IsAsciiDigit(c) || c is '.' or '-' or '/'))
            return IsValidCnpj(digits) ? digits : null;
        // 10 dígitos puros: telefone fixo com DDD, sem ambiguidade.
        if (digits.Length == 10 && digits == key && IsBrazilianPhone(digits))
            return $"+55{digits}";
        return null;
    }

    /// <summary>
    /// Máscara para a tela do dono conferir QUAL chave está salva sem
    /// a API devolver a chave inteira: e-mail mostra o começo e o
    /// domínio abreviado, telefone/CPF/CNPJ mostram só o final,
    /// aleatória mostra só o começo.
    /// </summary>
    public static string Mask(string key)
    {
        if (key.Contains('@'))
        {
            var parts = key.Split('@', 2);
            var local = parts[0];
            var domain = parts[1];
            var dot = domain.LastIndexOf('.');
            var domainHead = dot > 0 ? domain[..dot] : domain;
            var domainTail = dot > 0 ? domain[dot..] : string.Empty;
            return $"{Head(local, 2)}***@{Head(domainHead, 1)}***{domainTail}";
        }
        if (key.StartsWith('+'))
            return $"+55 ** *****-{key[^4..]}";
        if (Guid.TryParseExact(key, "D", out _))
            return $"{key[..4]}***-****-****-****-************";
        if (key.Length == 11 && key.All(char.IsAsciiDigit))
            return $"***.***.***-{key[^2..]}";
        if (key.Length == 14 && key.All(char.IsAsciiDigit))
            return $"**.***.***/****-{key[^2..]}";
        return $"{Head(key, 2)}***";
    }

    private static string Head(string value, int length) =>
        value[..Math.Min(length, value.Length)];

    private static bool IsBrazilianPhone(string digits) =>
        digits.Length is 10 or 11
        && digits[0] != '0'
        // Celular (11 dígitos) tem o 9 na frente do número.
        && (digits.Length == 10 || digits[2] == '9');

    private static bool IsValidCpf(string digits)
    {
        if (digits.Distinct().Count() == 1)
            return false;
        return CheckDigit(digits, 9) == digits[9] - '0'
            && CheckDigit(digits, 10) == digits[10] - '0';

        static int CheckDigit(string value, int length)
        {
            var sum = 0;
            for (var i = 0; i < length; i++)
                sum += (value[i] - '0') * (length + 1 - i);
            var rest = sum * 10 % 11;
            return rest == 10 ? 0 : rest;
        }
    }

    private static bool IsValidCnpj(string digits)
    {
        if (digits.Distinct().Count() == 1)
            return false;
        return CheckDigit(digits, 12) == digits[12] - '0'
            && CheckDigit(digits, 13) == digits[13] - '0';

        static int CheckDigit(string value, int length)
        {
            var sum = 0;
            var weight = length - 7;
            for (var i = 0; i < length; i++)
            {
                sum += (value[i] - '0') * weight;
                weight = weight == 2 ? 9 : weight - 1;
            }
            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();
}

/// <summary>
/// Payload Pix "copia e cola" (EMV/BR Code, Manual de Padrões do
/// BCB): campos TLV com GUI br.gov.bcb.pix, chave, valor exato com 2
/// casas, nome do recebedor normalizado (sem acento, maiúsculas, até
/// 25) e cidade (até 15), txid alfanumérico até 25 e CRC16-CCITT
/// (polinômio 0x1021, inicial 0xFFFF) no campo 63. Gerado sempre do
/// snapshot do pedido/parte — trocar a chave do local depois não
/// muda copia-e-cola de pedido aberto.
/// </summary>
public static class PixPayload
{
    /// <summary>
    /// Normaliza nome/cidade para o payload: sem diacríticos,
    /// maiúsculas, só letras/números/espaço, espaços colapsados e
    /// truncado no limite do campo. Vazio = não serve para o Pix
    /// (a configuração é recusada antes, na Application).
    /// </summary>
    public static string NormalizeReceiverText(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c)
                == UnicodeCategory.NonSpacingMark)
                continue;
            var upper = char.ToUpperInvariant(c);
            if (char.IsAsciiLetterOrDigit(upper))
                builder.Append(upper);
            else if (char.IsWhiteSpace(c) || c is '-' or '\'')
                builder.Append(' ');
            // Qualquer outro sinal some (o padrão é conservador).
        }
        var collapsed = string.Join(' ',
            builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= maxLength
            ? collapsed
            : collapsed[..maxLength].TrimEnd();
    }

    /// <summary>Monta o copia-e-cola completo, com CRC.</summary>
    public static string Build(string pixKey, decimal amount,
        string receiverName, string receiverCity, string txId)
    {
        var merchantAccount = Field("00", "br.gov.bcb.pix")
            + Field("01", pixKey.Trim());
        var additionalData = Field("05", txId.Trim());
        var payload = Field("00", "01")
            + Field("26", merchantAccount)
            + Field("52", "0000")
            + Field("53", "986")
            + Field("54", amount.ToString("0.00",
                CultureInfo.InvariantCulture))
            + Field("58", "BR")
            + Field("59", NormalizeReceiverText(receiverName, 25))
            + Field("60", NormalizeReceiverText(receiverCity, 15))
            + Field("62", additionalData)
            + "6304";
        return payload + Crc16Ccitt(payload).ToString("X4",
            CultureInfo.InvariantCulture);
    }

    /// <summary>CRC16-CCITT (0xFFFF, polinômio 0x1021) do payload sem o valor do campo 63.</summary>
    public static ushort Crc16Ccitt(string payload)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(payload))
        {
            crc ^= (ushort)(b << 8);
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 0x8000) != 0
                    ? (ushort)((crc << 1) ^ 0x1021)
                    : (ushort)(crc << 1);
        }
        return crc;
    }

    private static string Field(string id, string value) =>
        $"{id}{value.Length:00}{value}";
}
