namespace Parking.Application.Interfaces;

/// <summary>
/// Guarda uma foto (galeria do local, foto de item do cardápio e foto
/// de perfil do usuário) e devolve a URL pública que fica salva no
/// banco (ParkingLotPhoto.Url, capa em ParkingLot.PhotoUrl,
/// MenuItem.PhotoUrl, User.AvatarUrl).
///
/// Dois modos, escolhidos pela configuração Storage:Provider:
/// - Local (padrão): disco local em wwwroot/uploads, URL relativa
///   /uploads/parking-lots/{id}/{guid}.ext (local/cardápio) ou
///   /uploads/avatars/{userId}/{guid}.ext (perfil), servida pela
///   própria API.
/// - S3: storage de objetos compatível com S3 (Cloudflare R2 no combo
///   gratuito), URL absoluta {PublicBaseUrl}/parking-lots/{id}/{guid}.ext
///   ou {PublicBaseUrl}/avatars/{userId}/{guid}.ext.
///   O front já resolve URL absoluta; foto antiga /uploads/... continua
///   como está (servida pela API enquanto o arquivo existir).
/// </summary>
public interface IPhotoStorage
{
    /// <summary>Salva o arquivo e retorna a URL pública (relativa no Local, absoluta no S3).</summary>
    Task<string> SaveAsync(Guid parkingLotId, Stream content, string extension,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Salva a foto de perfil em chave própria de avatar
    /// (avatars/{userId}/{guid}.ext — nunca misturada com as fotos de
    /// local) e retorna a URL pública (relativa no Local, absoluta no
    /// S3). Nome GUID novo a cada troca: URL imutável/cacheável e a
    /// anterior é apagada à parte, best-effort, via DeleteAsync.
    /// </summary>
    Task<string> SaveAvatarAsync(Guid userId, Stream content, string extension,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Salva o banner de um evento em chave própria
    /// (events/{eventId}/{guid}.ext — nunca misturada com fotos de
    /// local nem avatar) e retorna a URL pública (relativa no Local,
    /// absoluta no S3). Mesmo desenho do avatar: nome GUID novo a cada
    /// troca e a anterior é apagada à parte, best-effort, via
    /// DeleteAsync.
    /// </summary>
    Task<string> SaveEventImageAsync(Guid eventId, Stream content, string extension,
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
