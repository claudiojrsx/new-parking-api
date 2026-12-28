using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Formato da transmissão de uma <see cref="PlaceCamera"/>: os códigos da
/// API ("hls"/"snapshot") são mapeados na Application e a coluna grava o
/// mesmo texto (configuração na Infrastructure).
/// </summary>
public enum PlaceCameraKind
{
    /// <summary>Vídeo ao vivo HLS (playlist .m3u8).</summary>
    Hls = 1,
    /// <summary>Imagem parada atualizada de tempos em tempos (.jpg/.png/.webp).</summary>
    Snapshot = 2,
}

/// <summary>
/// Câmera de um local (estacionamento, quiosque ou bar — qualquer tipo):
/// o dono cadastra a URL HTTPS pública da transmissão (HLS ou snapshot) e
/// decide se ela é pública (aparece no detalhe público, para o visitante
/// ver o movimento antes de ir) ou privada (só ele vê, na área do dono).
///
/// O servidor NUNCA busca nem faz proxy da <see cref="StreamUrl"/>: quem
/// conecta na origem é o navegador do visitante. A validação forte do
/// formato (só HTTPS, sem credencial embutida, sem localhost/IP privado)
/// é da Application; aqui ficam as invariantes de tamanho e ordem.
///
/// Câmera pública exige o aceite do dono (responsabilidade pelas imagens
/// e pela privacidade de quem aparece): <see cref="ConsentAcceptedAt"/>
/// guarda quando ele aceitou (UTC). Privada criada sem aceite fica com o
/// carimbo null até ser tornada pública.
///
/// Ordenada por <see cref="SortOrder"/> (0, 1, 2..., sem buracos:
/// reordenar/excluir renumera). Teto de 4 por local é regra da
/// Application. Excluir o local (FK) exclui as câmeras em cascata — a
/// exclusão do local é lógica (IsActive), então na prática nada se perde.
/// </summary>
public class PlaceCamera
{
    private PlaceCamera() { } // EF Core

    private PlaceCamera(Guid parkingLotId, string name, string streamUrl,
        PlaceCameraKind kind, bool isPublic, int sortOrder,
        DateTime? consentAcceptedAtUtc, DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Name = name;
        StreamUrl = streamUrl;
        Kind = kind;
        IsPublic = isPublic;
        SortOrder = sortOrder;
        ConsentAcceptedAt = consentAcceptedAtUtc;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    /// <summary>URL HTTPS da transmissão (HLS .m3u8 ou imagem snapshot).</summary>
    public string StreamUrl { get; private set; } = string.Empty;
    public PlaceCameraKind Kind { get; private set; }
    /// <summary>true = visível no detalhe público; false = só o dono vê.</summary>
    public bool IsPublic { get; private set; }
    /// <summary>Posição na lista do local (0 = primeira). Sem buracos.</summary>
    public int SortOrder { get; private set; }
    /// <summary>Quando o dono aceitou exibir publicamente (UTC); null = nunca aceitou.</summary>
    public DateTime? ConsentAcceptedAt { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    /// <summary>Nome da câmera: 2–80 caracteres depois de aparar.</summary>
    public const int MinNameLength = 2;
    public const int MaxNameLength = 80;
    /// <summary>Tamanho máximo da URL da transmissão.</summary>
    public const int MaxStreamUrlLength = 2048;

    public static PlaceCamera Create(Guid parkingLotId, string name, string streamUrl,
        PlaceCameraKind kind, bool isPublic, int sortOrder,
        DateTime? consentAcceptedAtUtc, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (sortOrder < 0)
            throw new DomainException("Ordem da câmera não pode ser negativa.");
        return new PlaceCamera(parkingLotId, ValidateName(name),
            ValidateStreamUrl(streamUrl), ValidateKind(kind), isPublic, sortOrder,
            AsUtc(consentAcceptedAtUtc),
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    /// <summary>
    /// Edita os campos da câmera (a ordem é método próprio). O carimbo de
    /// consentimento final é decidido pela Application (aceite novo
    /// carimba agora; sem aceite novo, o carimbo anterior é preservado).
    /// </summary>
    public void Update(string name, string streamUrl, PlaceCameraKind kind,
        bool isPublic, DateTime? consentAcceptedAtUtc, DateTime nowUtc)
    {
        Name = ValidateName(name);
        StreamUrl = ValidateStreamUrl(streamUrl);
        Kind = ValidateKind(kind);
        IsPublic = isPublic;
        ConsentAcceptedAt = AsUtc(consentAcceptedAtUtc);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Move a câmera para outra posição da lista do local.</summary>
    public void SetSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
            throw new DomainException("Ordem da câmera não pode ser negativa.");
        SortOrder = sortOrder;
    }

    private static DateTime? AsUtc(DateTime? value) =>
        value is { } dateTime
            ? DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
            : null;

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < MinNameLength or > MaxNameLength)
            throw new DomainException(
                $"Nome da câmera deve ter de {MinNameLength} a {MaxNameLength} caracteres.");
        return trimmed;
    }

    private static string ValidateStreamUrl(string? streamUrl)
    {
        var trimmed = streamUrl?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            throw new DomainException("URL da transmissão (streamUrl) é obrigatória.");
        if (trimmed.Length > MaxStreamUrlLength)
            throw new DomainException(
                $"URL da transmissão (streamUrl) deve ter no máximo {MaxStreamUrlLength} caracteres.");
        return trimmed;
    }

    private static PlaceCameraKind ValidateKind(PlaceCameraKind kind) =>
        Enum.IsDefined(kind)
            ? kind
            : throw new DomainException(
                "Tipo da câmera (kind) inválido. Use \"hls\" (vídeo ao vivo) " +
                "ou \"snapshot\" (imagem atualizada).");
}
