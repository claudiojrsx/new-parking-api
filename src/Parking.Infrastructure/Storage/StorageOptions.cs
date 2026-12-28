namespace Parking.Infrastructure.Storage;

/// <summary>
/// Seção "Storage" do appsettings: onde as fotos (galeria do local e
/// foto de item do cardápio) são guardadas.
///
/// - <see cref="Provider"/> = "Local" (padrão): disco local em
///   wwwroot/uploads, URL pública relativa /uploads/... — o
///   comportamento de sempre, intacto no desenvolvimento e no deploy
///   com volume (VPS/Oracle).
/// - <see cref="Provider"/> = "S3": storage de objetos compatível com
///   S3 (Cloudflare R2 no combo gratuito Render+Neon+R2; MinIO/AWS S3
///   também falam o mesmo protocolo). A URL pública da foto nasce
///   absoluta: {PublicBaseUrl}/parking-lots/{id}/{guid}.ext.
///
/// Em produção tudo vem de variáveis de ambiente: Storage__Provider,
/// Storage__S3__Bucket, Storage__S3__Endpoint, Storage__S3__AccessKey,
/// Storage__S3__SecretKey, Storage__S3__PublicBaseUrl e
/// Storage__S3__Region. As chaves de acesso nunca vão para o código,
/// para o appsettings versionado nem para o Git.
/// </summary>
public class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>"Local" (padrão) ou "S3".</summary>
    public string Provider { get; set; } = "Local";

    public S3StorageOptions S3 { get; set; } = new();

    public bool IsS3 => string.Equals(Provider?.Trim(), "S3",
        StringComparison.OrdinalIgnoreCase);

    public bool IsLocal => string.IsNullOrWhiteSpace(Provider)
        || string.Equals(Provider.Trim(), "Local",
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Valida a configuração na subida. Provider desconhecido ou S3 sem
    /// campo obrigatório = falha imediata com mensagem em português
    /// nomeando a variável que falta (nunca o valor de segredo nenhum).
    /// </summary>
    public void Validate()
    {
        if (IsLocal)
            return;

        if (!IsS3)
            throw new InvalidOperationException(
                $"Storage:Provider inválido: \"{Provider}\". Use \"Local\" " +
                "(disco local, padrão) ou \"S3\" (Cloudflare R2 / S3-compatível). " +
                "Em produção: variável de ambiente Storage__Provider.");

        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(S3.Bucket)) missing.Add("Storage__S3__Bucket");
        if (string.IsNullOrWhiteSpace(S3.Endpoint)) missing.Add("Storage__S3__Endpoint");
        if (string.IsNullOrWhiteSpace(S3.AccessKey)) missing.Add("Storage__S3__AccessKey");
        if (string.IsNullOrWhiteSpace(S3.SecretKey)) missing.Add("Storage__S3__SecretKey");
        if (string.IsNullOrWhiteSpace(S3.PublicBaseUrl)) missing.Add("Storage__S3__PublicBaseUrl");
        if (missing.Count > 0)
            throw new InvalidOperationException(
                "Storage:Provider=S3, mas falta configuração obrigatória: " +
                string.Join(", ", missing) + ". " +
                "Preencha as variáveis de ambiente (no Render: Environment do serviço; " +
                "local: seção Storage:S3 do appsettings.Development.json, fora do Git). " +
                "Ver parking-deploy/PUBLICAR-GRATIS.md, passo do Cloudflare R2.");

        // Endpoint e PublicBaseUrl precisam ser URLs absolutas http(s).
        // (http só faz sentido em teste local, ex.: MinIO; no R2 é https.)
        if (!IsAbsoluteHttpUrl(S3.Endpoint))
            throw new InvalidOperationException(
                "Storage:S3:Endpoint inválido: precisa ser uma URL absoluta http(s), " +
                "ex.: https://<account-id>.r2.cloudflarestorage.com " +
                "(variável Storage__S3__Endpoint).");
        if (!IsAbsoluteHttpUrl(S3.PublicBaseUrl))
            throw new InvalidOperationException(
                "Storage:S3:PublicBaseUrl inválido: precisa ser uma URL absoluta http(s), " +
                "ex.: https://pub-<id>.r2.dev ou o domínio customizado do bucket " +
                "(variável Storage__S3__PublicBaseUrl).");

        // Normaliza uma vez: sem espaços nem barra no final, para a URL
        // pública sair sempre {PublicBaseUrl}/{chave} sem barra dupla.
        S3.Bucket = S3.Bucket.Trim();
        S3.Endpoint = S3.Endpoint.Trim().TrimEnd('/');
        S3.AccessKey = S3.AccessKey.Trim();
        S3.SecretKey = S3.SecretKey.Trim();
        S3.PublicBaseUrl = S3.PublicBaseUrl.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(S3.Region))
            S3.Region = "auto";
        S3.Region = S3.Region.Trim();
    }

    private static bool IsAbsoluteHttpUrl(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}

/// <summary>Subseção "Storage:S3" (Cloudflare R2 ou outro S3-compatível).</summary>
public class S3StorageOptions
{
    /// <summary>Nome do bucket (ex.: mare-fotos).</summary>
    public string Bucket { get; set; } = string.Empty;

    /// <summary>
    /// Endpoint da API S3, sem o bucket no caminho (path-style):
    /// https://&lt;account-id&gt;.r2.cloudflarestorage.com no R2.
    /// </summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>Access Key ID do token S3 (segredo: só variável de ambiente).</summary>
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>Secret Access Key do token S3 (segredo: só variável de ambiente).</summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// Base pública de leitura das fotos, sem barra no final:
    /// https://pub-&lt;id&gt;.r2.dev (acesso público do R2) ou domínio
    /// customizado ligado ao bucket. É ela que aparece nas URLs das
    /// fotos no front — não é o Endpoint da API S3.
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>Região da assinatura SigV4. No R2 é sempre "auto" (padrão).</summary>
    public string Region { get; set; } = "auto";
}
