namespace Parking.Application.Interfaces;

/// <summary>
/// Guarda uma foto (galeria do local e foto de item do cardápio) e
/// devolve a URL pública que fica salva no banco (ParkingLotPhoto.Url,
/// capa em ParkingLot.PhotoUrl, MenuItem.PhotoUrl).
///
/// Dois modos, escolhidos pela configuração Storage:Provider:
/// - Local (padrão): disco local em wwwroot/uploads, URL relativa
///   /uploads/parking-lots/{id}/{guid}.ext servida pela própria API.
/// - S3: storage de objetos compatível com S3 (Cloudflare R2 no combo
///   gratuito), URL absoluta {PublicBaseUrl}/parking-lots/{id}/{guid}.ext.
///   O front já resolve URL absoluta; foto antiga /uploads/... continua
///   como está (servida pela API enquanto o arquivo existir).
/// </summary>
public interface IPhotoStorage
{
    /// <summary>Salva o arquivo e retorna a URL pública (relativa no Local, absoluta no S3).</summary>
    Task<string> SaveAsync(Guid parkingLotId, Stream content, string extension,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Apaga o arquivo apontado pela URL pública, best-effort: ignora
    /// silenciosamente URL que não é upload nosso no modo atual (ex.:
    /// /uploads/... antigo com o storage em S3, ou URL absoluta com o
    /// storage em Local) e arquivo que já não existe. Nunca lança por
    /// falha de exclusão — quem chama já gravou a remoção no banco.
    /// </summary>
    Task DeleteAsync(string? publicUrl, CancellationToken cancellationToken = default);
}
