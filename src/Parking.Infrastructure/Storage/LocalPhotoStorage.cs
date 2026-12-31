using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Storage;

/// <summary>
/// Fotos em disco local (Storage:Provider=Local, o padrão):
/// wwwroot/uploads/parking-lots/{id}/{guid}.ext (local/cardápio) e
/// wwwroot/uploads/avatars/{userId}/{guid}.ext (foto de perfil),
/// servidas pelo UseStaticFiles da API com URL relativa /uploads/... .
/// A alternativa para hospedagem sem disco persistente é o
/// S3PhotoStorage (Storage:Provider=S3, Cloudflare R2) — mesma
/// interface, URL absoluta.
///
/// O <paramref name="uploadsRootPath"/> recebido é a pasta
/// wwwroot/uploads/parking-lots (Program.cs, como sempre); a pasta de
/// avatars é a irmã dela (wwwroot/uploads/avatars), derivada aqui —
/// nenhuma configuração nova e as fotos de local não mudam de lugar.
/// </summary>
public class LocalPhotoStorage(string uploadsRootPath) : IPhotoStorage
{
    /// <summary>Prefixo público das fotos de local (bate com a pasta dentro de wwwroot).</summary>
    public const string PublicPrefix = "/uploads/parking-lots";

    /// <summary>Prefixo público das fotos de perfil.</summary>
    public const string AvatarPublicPrefix = "/uploads/avatars";

    /// <summary>Prefixo público dos banners de evento.</summary>
    public const string EventPublicPrefix = "/uploads/events";

    // Pasta irmã da de parking-lots: wwwroot/uploads/avatars.
    private string AvatarsRootPath => Path.Combine(
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(uploadsRootPath))
            ?? uploadsRootPath,
        "avatars");

    // Pasta irmã da de parking-lots: wwwroot/uploads/events.
    private string EventsRootPath => Path.Combine(
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(uploadsRootPath))
            ?? uploadsRootPath,
        "events");

    public Task<string> SaveAsync(Guid parkingLotId, Stream content, string extension,
        CancellationToken cancellationToken = default) =>
        SaveUnderAsync(uploadsRootPath, PublicPrefix, parkingLotId, content,
            extension, cancellationToken);

    public Task<string> SaveAvatarAsync(Guid userId, Stream content, string extension,
        CancellationToken cancellationToken = default) =>
        SaveUnderAsync(AvatarsRootPath, AvatarPublicPrefix, userId, content,
            extension, cancellationToken);

    public Task<string> SaveEventImageAsync(Guid eventId, Stream content, string extension,
        CancellationToken cancellationToken = default) =>
        SaveUnderAsync(EventsRootPath, EventPublicPrefix, eventId, content,
            extension, cancellationToken);

    private static async Task<string> SaveUnderAsync(string rootPath,
        string publicPrefix, Guid ownerId, Stream content, string extension,
        CancellationToken cancellationToken)
    {
        var folder = Path.Combine(rootPath, ownerId.ToString("D"));
        Directory.CreateDirectory(folder);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(folder, fileName);
        await using (var file = File.Create(fullPath))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        return $"{publicPrefix}/{ownerId:D}/{fileName}";
    }

    public Task DeleteAsync(string? publicPath,
        CancellationToken cancellationToken = default)
    {
        // Só apaga arquivo nosso: caminho relativo de upload (local ou
        // avatar), sem ".." nem separadores escapando da pasta do dono.
        var (rootPath, publicPrefix) =
            publicPath is not null
            && publicPath.StartsWith(AvatarPublicPrefix + "/", StringComparison.Ordinal)
                ? (AvatarsRootPath, AvatarPublicPrefix)
                : publicPath is not null
                && publicPath.StartsWith(EventPublicPrefix + "/", StringComparison.Ordinal)
                    ? (EventsRootPath, EventPublicPrefix)
                    : (uploadsRootPath, PublicPrefix);
        if (string.IsNullOrWhiteSpace(publicPath)
            || !publicPath.StartsWith(publicPrefix + "/", StringComparison.Ordinal))
            return Task.CompletedTask;

        var relative = publicPath[(publicPrefix.Length + 1)..];
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var ownerId))
            return Task.CompletedTask;

        var fileName = Path.GetFileName(parts[1]);
        if (string.IsNullOrWhiteSpace(fileName))
            return Task.CompletedTask;

        var fullPath = Path.Combine(rootPath, ownerId.ToString("D"), fileName);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
        return Task.CompletedTask;
    }
}
