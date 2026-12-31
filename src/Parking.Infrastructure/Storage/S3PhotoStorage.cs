using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Storage;

/// <summary>
/// Fotos em storage de objetos compatível com S3 (Cloudflare R2 no
/// combo gratuito; MinIO e AWS S3 falam o mesmo protocolo).
///
/// Decisão: assinatura AWS Signature V4 própria com HttpClient, sem
/// pacote novo. Só precisamos de duas operações (PUT e DELETE de um
/// objeto, path-style: {Endpoint}/{Bucket}/{chave}), então o SDK da
/// AWS (AWSSDK.S3) seria peso e risco de restore no build gratuito
/// para nada. A assinatura é a parte delicada — por isso ela é
/// testada contra um MinIO de verdade, que confere a assinatura como
/// o R2 confere (ver README, seção Storage de fotos).
///
/// Chave do objeto: a mesma organização do disco local, sem o prefixo
/// /uploads — parking-lots/{id}/{guid}.ext (galeria e foto de item do
/// cardápio, igual ao Local) e avatars/{userId}/{guid}.ext (foto de
/// perfil). URL pública devolvida (e salva no banco):
/// {PublicBaseUrl}/parking-lots/{id}/{guid}.ext (ou .../avatars/...),
/// absoluta.
/// Nome GUID = conteúdo imutável, então o objeto sobe com
/// Cache-Control longo (1 ano, immutable) e o content-type certo.
///
/// Exclusão é best-effort como no Local: URL que não é nossa (ex.:
/// /uploads/... antiga, de antes da troca para S3) é ignorada, objeto
/// já ausente (404) é ok e falha de rede/servidor vira log de aviso —
/// nunca desfaz a ação do usuário depois do commit no banco. Foto
/// antiga em /uploads continua servida pela API enquanto o arquivo
/// existir no disco; migrar fotos antigas para o bucket é manual
/// (documentado no guia de publicação).
/// </summary>
public class S3PhotoStorage(
    S3StorageOptions options, ILogger<S3PhotoStorage> logger) : IPhotoStorage
{
    // Um HttpClient só para o processo (a classe é singleton): evita
    // esgotar sockets criando um por upload. Timeout folgado para
    // foto de 5 MB numa conexão lenta; o R2 responde rápido.
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(60)
    };

    private const string CacheControl = "public, max-age=31536000, immutable";

    public Task<string> SaveAsync(Guid parkingLotId, Stream content, string extension,
        CancellationToken cancellationToken = default) =>
        SaveKeyAsync($"parking-lots/{parkingLotId:D}/{Guid.NewGuid():N}{extension}",
            content, extension, cancellationToken);

    public Task<string> SaveAvatarAsync(Guid userId, Stream content, string extension,
        CancellationToken cancellationToken = default) =>
        SaveKeyAsync($"avatars/{userId:D}/{Guid.NewGuid():N}{extension}",
            content, extension, cancellationToken);

    public Task<string> SaveEventImageAsync(Guid eventId, Stream content, string extension,
        CancellationToken cancellationToken = default) =>
        SaveKeyAsync($"events/{eventId:D}/{Guid.NewGuid():N}{extension}",
            content, extension, cancellationToken);

    private async Task<string> SaveKeyAsync(string key, Stream content,
        string extension, CancellationToken cancellationToken)
    {

        // Bufferiza (foto validada tem no máximo 5 MB): precisamos do
        // tamanho e do hash SHA-256 do corpo para assinar o PUT.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();

        using var request = BuildSignedRequest(HttpMethod.Put, key, bytes);
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType =
            new MediaTypeHeaderValue(ContentTypeFor(extension));
        // Cache-Control vai no header da requisição (não no do
        // conteúdo): é assim que o S3/R2 guarda o metadado do objeto
        // e devolve na leitura pública.
        request.Headers.TryAddWithoutValidation("Cache-Control", CacheControl);

        using var response = await Http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await ReadS3ErrorAsync(response, cancellationToken);
            throw new InvalidOperationException(
                $"Falha ao enviar a foto para o storage S3 (HTTP {(int)response.StatusCode}" +
                (detail is null ? "" : $", código {detail}") +
                "). Confira Storage__S3__Bucket/Endpoint/AccessKey/SecretKey e se o " +
                "token tem permissão de escrita no bucket.");
        }

        return $"{options.PublicBaseUrl}/{key}";
    }

    public async Task DeleteAsync(string? publicUrl,
        CancellationToken cancellationToken = default)
    {
        var key = KeyFromPublicUrl(publicUrl);
        if (key is null)
            return; // não é foto nossa neste bucket (ex.: /uploads antigo)

        try
        {
            using var request = BuildSignedRequest(HttpMethod.Delete, key, []);
            using var response = await Http.SendAsync(request, cancellationToken);
            // 200/204 = apagou; 404 = já não existia. Os dois são ok.
            if (!response.IsSuccessStatusCode
                && response.StatusCode != System.Net.HttpStatusCode.NotFound)
            {
                var detail = await ReadS3ErrorAsync(response, cancellationToken);
                logger.LogWarning(
                    "Não foi possível apagar a foto {Key} do storage S3 (HTTP {Status}" +
                    "{Detail}). O registro já foi removido do banco; o objeto pode " +
                    "ficar órfão no bucket.",
                    key, (int)response.StatusCode,
                    detail is null ? "" : $", código {detail}");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex,
                "Falha de rede ao apagar a foto {Key} do storage S3. O registro já " +
                "foi removido do banco; o objeto pode ficar órfão no bucket.", key);
        }
    }

    /// <summary>
    /// Extrai a chave do objeto de uma URL pública nossa, conferindo o
    /// formato parking-lots/{guid}/{arquivo} ou
    /// avatars/{guid}/{arquivo}. Qualquer outra coisa (null,
    /// /uploads/..., URL de outro domínio) devolve null.
    /// </summary>
    private string? KeyFromPublicUrl(string? publicUrl)
    {
        if (string.IsNullOrWhiteSpace(publicUrl))
            return null;

        var prefix = options.PublicBaseUrl + "/";
        if (!publicUrl.StartsWith(prefix, StringComparison.Ordinal))
            return null;

        var key = publicUrl[prefix.Length..];
        var parts = key.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3
            || parts[0] is not ("parking-lots" or "avatars" or "events")
            || !Guid.TryParse(parts[1], out _)
            || parts[2].Contains("..", StringComparison.Ordinal))
            return null;

        return key;
    }

    private static string ContentTypeFor(string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };

    /// <summary>Lê o &lt;Code&gt; do XML de erro do S3, sem vazar o corpo inteiro.</summary>
    private static async Task<string?> ReadS3ErrorAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(body))
                return null;
            return XDocument.Parse(body).Root?.Element("Code")?.Value;
        }
        catch
        {
            return null;
        }
    }

    // ----- AWS Signature V4 (só o necessário: PUT/DELETE path-style) -----

    private HttpRequestMessage BuildSignedRequest(
        HttpMethod method, string key, byte[] payload)
    {
        var uri = new Uri($"{options.Endpoint}/{options.Bucket}/{key}");
        var now = DateTime.UtcNow;
        var amzDate = now.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var payloadHash = Sha256Hex(payload);

        // Headers assinados, em ordem alfabética (exigência do SigV4).
        // Content-Type/Cache-Control vão no conteúdo e não entram na
        // assinatura — o S3/R2 aceita header não assinado normalmente.
        var canonicalHeaders =
            $"host:{uri.Authority}\n" +
            $"x-amz-content-sha256:{payloadHash}\n" +
            $"x-amz-date:{amzDate}\n";
        const string signedHeaders = "host;x-amz-content-sha256;x-amz-date";

        var canonicalRequest = string.Join('\n',
            method.Method,
            uri.AbsolutePath, // já escapado; a chave só tem [a-z0-9/.-]
            string.Empty,     // sem query string
            canonicalHeaders,
            signedHeaders,
            payloadHash);

        var scope = $"{dateStamp}/{options.Region}/s3/aws4_request";
        var stringToSign = string.Join('\n',
            "AWS4-HMAC-SHA256",
            amzDate,
            scope,
            Sha256Hex(Encoding.UTF8.GetBytes(canonicalRequest)));

        var signingKey = DeriveSigningKey(dateStamp);
        var signature = Convert.ToHexString(
            HmacSha256(signingKey, stringToSign)).ToLowerInvariant();

        var request = new HttpRequestMessage(method, uri);
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("Authorization",
            $"AWS4-HMAC-SHA256 Credential={options.AccessKey}/{scope}, " +
            $"SignedHeaders={signedHeaders}, Signature={signature}");
        return request;
    }

    private byte[] DeriveSigningKey(string dateStamp)
    {
        var kDate = HmacSha256(
            Encoding.UTF8.GetBytes("AWS4" + options.SecretKey), dateStamp);
        var kRegion = HmacSha256(kDate, options.Region);
        var kService = HmacSha256(kRegion, "s3");
        return HmacSha256(kService, "aws4_request");
    }

    private static byte[] HmacSha256(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    }

    private static string Sha256Hex(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
