using System.Security.Cryptography;
using Parking.Application.Common;

namespace Parking.Infrastructure.Push;

/// <summary>
/// Seção "WebPush" da configuração: chaves VAPID dos avisos push no
/// celular. Só por ambiente — em produção, variáveis
/// <c>WebPush__PublicKey</c>, <c>WebPush__PrivateKey</c> e
/// <c>WebPush__Subject</c> (no Render: Environment do serviço da API);
/// local, seção WebPush do appsettings.Development.json (fora do Git).
/// A chave privada nunca vai para o código, appsettings versionado,
/// Git ou chat.
///
/// Comportamento (decisão documentada no README, seção Avisos push):
/// - Nenhuma das três: push <b>desligado gracioso</b> — a API sobe
///   normal, o log avisa uma vez e GET /me/push-subscriptions/config
///   responde enabled=false. É o estado de hoje em produção até as
///   variáveis serem criadas.
/// - Configuração parcial ou inválida (só algumas variáveis, chave
///   fora do formato, par que não casa, subject que não é mailto:/https:):
///   a API <b>recusa a subida</b> nomeando a variável problemática, sem
///   vazar valor nenhum — mesmo desenho de Jwt/Storage. Push é
///   opcional, mas configuração pela metade é erro de quem publicou e
///   precisa aparecer na hora, não virar "push não funciona" silencioso.
/// </summary>
public class WebPushOptions
{
    public const string SectionName = "WebPush";

    /// <summary>Chave pública VAPID (base64url, ponto P-256 de 65 bytes). Vai para o front assinar.</summary>
    public string PublicKey { get; set; } = string.Empty;

    /// <summary>Chave privada VAPID (base64url, 32 bytes). Segredo: só variável de ambiente.</summary>
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>Contato do servidor para o push service: mailto:voce@exemplo.com ou https://seu-dominio.</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>True depois de <see cref="Validate"/> com as três variáveis válidas.</summary>
    public bool IsEnabled { get; private set; }

    /// <summary>
    /// Valida e normaliza na subida. Sem nenhuma variável: desligado.
    /// Parcial/inválida: lança nomeando a variável (nunca o valor).
    /// </summary>
    public void Validate()
    {
        PublicKey = PublicKey?.Trim() ?? string.Empty;
        PrivateKey = PrivateKey?.Trim() ?? string.Empty;
        Subject = Subject?.Trim() ?? string.Empty;

        var present = new[]
        {
            ("WebPush__PublicKey", PublicKey),
            ("WebPush__PrivateKey", PrivateKey),
            ("WebPush__Subject", Subject),
        }.Where(item => item.Item2.Length > 0).ToList();

        if (present.Count == 0)
        {
            IsEnabled = false;
            return;
        }
        if (present.Count < 3)
        {
            var missing = new[]
                {
                    "WebPush__PublicKey", "WebPush__PrivateKey", "WebPush__Subject",
                }
                .Except(present.Select(item => item.Item1));
            throw new InvalidOperationException(
                "Web Push configurado pela metade: falta(m) " +
                string.Join(", ", missing) + ". Configure as três variáveis " +
                "WebPush__PublicKey, WebPush__PrivateKey e WebPush__Subject " +
                "(no Render: Environment do serviço; local: seção WebPush do " +
                "appsettings.Development.json) ou remova todas para desligar " +
                "o push. Ver README, seção Avisos push no celular.");
        }

        var publicBytes = Base64Url.TryDecode(PublicKey);
        if (publicBytes is not { Length: 65 } || publicBytes[0] != 0x04)
            throw new InvalidOperationException(
                "WebPush__PublicKey inválida: precisa ser a chave pública " +
                "VAPID em base64url (87 caracteres, ponto P-256). Gere o par " +
                "com `npx web-push generate-vapid-keys` e cole cada chave na " +
                "sua variável. Ver README, seção Avisos push no celular.");

        var privateBytes = Base64Url.TryDecode(PrivateKey);
        if (privateBytes is not { Length: 32 })
            throw new InvalidOperationException(
                "WebPush__PrivateKey inválida: precisa ser a chave privada " +
                "VAPID em base64url (43 caracteres). Gere o par com " +
                "`npx web-push generate-vapid-keys` e cole cada chave na sua " +
                "variável, sem trocar pública com privada. Ver README, " +
                "seção Avisos push no celular.");

        if (!IsValidSubject(Subject))
            throw new InvalidOperationException(
                "WebPush__Subject inválido: precisa ser um contato " +
                "mailto:voce@exemplo.com ou uma URL https:// do seu domínio " +
                "(é quem o push service procura se algo der errado). " +
                "Ver README, seção Avisos push no celular.");

        if (!KeyPairMatches(publicBytes, privateBytes))
            throw new InvalidOperationException(
                "WebPush__PublicKey e WebPush__PrivateKey não formam um par " +
                "VAPID: confira se as duas vieram da mesma geração " +
                "(`npx web-push generate-vapid-keys`) e se não foram " +
                "trocadas. Ver README, seção Avisos push no celular.");

        IsEnabled = true;
    }

    private static bool IsValidSubject(string subject)
    {
        if (subject.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            var email = subject["mailto:".Length..].Trim();
            return email.Contains('@') && !email.Contains(' ')
                && email.Length >= 3;
        }
        return Uri.TryCreate(subject, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && !string.IsNullOrWhiteSpace(uri.Host);
    }

    /// <summary>
    /// Deriva a chave pública da privada (P-256) e compara com a
    /// configurada: par trocado/misturado falha na subida em vez de
    /// todo envio ser recusado pelo push service depois.
    /// </summary>
    private static bool KeyPairMatches(byte[] publicBytes, byte[] privateBytes)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportParameters(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                D = privateBytes,
            });
            var parameters = ecdsa.ExportParameters(false);
            if (parameters.Q.X is not { Length: 32 }
                || parameters.Q.Y is not { Length: 32 })
                return false;
            return publicBytes.AsSpan(1, 32).SequenceEqual(parameters.Q.X)
                && publicBytes.AsSpan(33, 32).SequenceEqual(parameters.Q.Y);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
