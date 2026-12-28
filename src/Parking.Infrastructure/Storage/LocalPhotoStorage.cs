using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Storage;

/// <summary>
/// Fotos da galeria em disco local: wwwroot/uploads/parking-lots/{id}/{guid}.ext,
/// servida pelo UseStaticFiles da API. Em produção, migrar para storage de
/// objetos (S3/Azure Blob) implementando a mesma interface.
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

    public void Delete(string? publicPath)
    {
        // Só apaga arquivo nosso: caminho relativo de upload, sem ".." nem
        // separadores escapando da pasta do estacionamento.
        if (string.IsNullOrWhiteSpace(publicPath)
            || !publicPath.StartsWith(PublicPrefix + "/", StringComparison.Ordinal))
            return;

        var relative = publicPath[(PublicPrefix.Length + 1)..];
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var parkingLotId))
            return;

        var fileName = Path.GetFileName(parts[1]);
        if (string.IsNullOrWhiteSpace(fileName))
            return;

        var fullPath = Path.Combine(uploadsRootPath, parkingLotId.ToString("D"), fileName);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
    }
}
