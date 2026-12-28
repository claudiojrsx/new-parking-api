namespace Parking.Application.Dtos;

/// <summary>
/// Câmera do local na área do dono (pública ou privada), ordenada por
/// sortOrder (0, 1, 2..., sem buracos). <paramref name="Kind"/> é "hls"
/// (vídeo ao vivo, playlist .m3u8) ou "snapshot" (imagem .jpg/.jpeg/.png/
/// .webp atualizada de tempos em tempos). <paramref name="IsPublic"/>
/// true = aparece no detalhe público; false = só o dono vê.
/// <paramref name="ConsentAcceptedAt"/> é quando o dono aceitou exibir
/// publicamente (UTC, ISO 8601); null = nunca aceitou (câmera privada
/// criada sem aceite). O servidor não busca nem faz proxy da
/// <paramref name="StreamUrl"/>: quem conecta na origem é o navegador.
/// </summary>
public record PlaceCameraResponse(
    Guid Id,
    string Name,
    string StreamUrl,
    string Kind,
    bool IsPublic,
    int SortOrder,
    DateTime? ConsentAcceptedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>
/// Câmera pública no DTO público do local (busca, detalhe e by-ids):
/// só câmeras públicas entram aqui — a URL de uma câmera privada nunca
/// aparece em resposta pública.
/// </summary>
public record PublicPlaceCameraResponse(
    Guid Id,
    string Name,
    string StreamUrl,
    string Kind,
    int SortOrder);

/// <summary>
/// Criar/editar câmera (POST/PUT). Nome de 2 a 80 caracteres. streamUrl
/// precisa ser HTTPS pública de verdade: sem usuário/senha embutidos,
/// sem localhost nem IP privado/reservado, até 2048 caracteres — o
/// servidor só valida o formato, não busca nem faz proxy da URL (a
/// origem precisa servir HTTPS com CORS liberado para o navegador do
/// visitante conectar direto). kind é opcional: a extensão da URL
/// decide (.m3u8 = "hls"; .jpg/.jpeg/.png/.webp = "snapshot"); sem
/// extensão conhecida, kind é obrigatório; kind divergente da extensão
/// conhecida é 400. isPublic omitido assume false (privada).
/// consentAccepted=true é obrigatório para criar câmera pública, para
/// tornar uma câmera pública e para trocar a URL de uma câmera pública
/// (o aceite fica carimbado em consentAcceptedAt); câmera privada pode
/// ser criada sem aceite.
/// </summary>
public record UpsertPlaceCameraRequest(
    string? Name,
    string? StreamUrl,
    string? Kind,
    bool? IsPublic,
    bool? ConsentAccepted);

/// <summary>
/// Nova ordem das câmeras: ids de TODAS as câmeras do local, na ordem
/// desejada. Id faltando, repetido ou de outro local é 400.
/// </summary>
public record ReorderPlaceCamerasRequest(IReadOnlyList<Guid>? CameraIds);
