using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Storage;

/// <summary>
/// Fotos em disco local (Storage:Provider=Local, o padrão):
/// wwwroot/uploads/parking-lots/{id}/{guid}.ext, servida pelo
/// UseStaticFiles da API com URL relativa /uploads/... . A alternativa
/// para hospedagem sem disco persistente é o S3PhotoStorage
/// (Storage:Provider=S3, Cloudflare R2) — mesma interface, URL absoluta.
/// </summary>
public class LocalPhotoStorage(string uploadsRootPath) : IPhotoStorage
{
    /// <summary>Prefixo público das fotos (bate com a pasta dentro de wwwroot).</summary>
    public const string PublicPrefix = "/uploads/parking-lots";

    public async Task<string> SaveAsync(Guid parkingLotId, Stream content, string extension,
        CancellationToken cancellationToken = default)
    {
        var folder = Path.Combine(uploadsRootPath, parkingLotId.ToString("D"));
        Directory.CreateDirectory(folder);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(folder, fileName);
        await using (var file = File.Create(fullPath))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        return $"{PublicPrefix}/{parkingLotId:D}/{fileName}";
    }

    public Task DeleteAsync(string? publicPath,
        CancellationToken cancellationToken = default)
    {
        // Só apaga arquivo nosso: caminho relativo de upload, sem ".." nem
        // separadores escapando da pasta do estacionamento.
        if (string.IsNullOrWhiteSpace(publicPath)
            || !publicPath.StartsWith(PublicPrefix + "/", StringComparison.Ordinal))
            return Task.CompletedTask;

        var relative = publicPath[(PublicPrefix.Length + 1)..];
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var parkingLotId))
            return Task.CompletedTask;

        var fileName = Path.GetFileName(parts[1]);
        if (string.IsNullOrWhiteSpace(fileName))
            return Task.CompletedTask;

        var fullPath = Path.Combine(uploadsRootPath, parkingLotId.ToString("D"), fileName);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
        return Task.CompletedTask;
    }
}
