using Parking.Application.Common;

namespace Parking.Application.Services;

/// <summary>
/// Validação única de foto enviada (galeria do local e foto de item do
/// cardápio): JPEG, PNG ou WebP de até 5 MB, conferidos por extensão,
/// content-type e assinatura (magic bytes), para um .txt renomeado não
/// passar. Devolve o conteúdo bufferizado + a extensão canônica para a
/// gravação no <see cref="Interfaces.IPhotoStorage"/>.
/// </summary>
public static class PhotoValidation
{
    /// <summary>Tamanho máximo de cada foto: 5 MB.</summary>
    public const long MaxPhotoBytes = 5 * 1024 * 1024;

    /// <summary>Um arquivo de foto recebido no upload (multipart).</summary>
    public record PhotoUpload(Stream Content, string? FileName, string? ContentType, long Length);

    public static async Task<(MemoryStream Content, string Extension)> ValidateAsync(
        PhotoUpload file, CancellationToken cancellationToken = default)
    {
        if (file.Length <= 0)
            throw new ValidationException("Selecione uma foto para enviar.");
        if (file.Length > MaxPhotoBytes)
            throw new ValidationException("Cada foto deve ter no máximo 5 MB.");

        // Lê a assinatura sem perder o começo do arquivo para a gravação.
        var header = new byte[12];
        var headerLength = await ReadUpToAsync(file.Content, header, cancellationToken);
        var detected = DetectImage(header.AsSpan(0, headerLength));
        var extension = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();

        if (detected is null
            || !detected.Value.Extensions.Contains(extension)
            || !string.Equals(file.ContentType, detected.Value.ContentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("Formato de foto não aceito. Envie uma imagem JPEG, PNG ou WebP.");
        }

        var buffered = new MemoryStream();
        await buffered.WriteAsync(header.AsMemory(0, headerLength), cancellationToken);
        await file.Content.CopyToAsync(buffered, cancellationToken);
        buffered.Position = 0;
        return (buffered, detected.Value.CanonicalExtension);
    }

    private readonly record struct DetectedImage(
        string CanonicalExtension, string ContentType, string[] Extensions);

    /// <summary>Reconhece JPEG/PNG/WebP pela assinatura (magic bytes) do arquivo.</summary>
    private static DetectedImage? DetectImage(ReadOnlySpan<byte> header)
    {
        // JPEG: FF D8 FF
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return new DetectedImage(".jpg", "image/jpeg", [".jpg", ".jpeg"]);

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (header.Length >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            return new DetectedImage(".png", "image/png", [".png"]);

        // WebP: "RIFF" + 4 bytes de tamanho + "WEBP"
        if (header.Length >= 12
            && header[0] == (byte)'R' && header[1] == (byte)'I'
            && header[2] == (byte)'F' && header[3] == (byte)'F'
            && header[8] == (byte)'W' && header[9] == (byte)'E'
            && header[10] == (byte)'B' && header[11] == (byte)'P')
            return new DetectedImage(".webp", "image/webp", [".webp"]);

        return null;
    }

    private static async Task<int> ReadUpToAsync(Stream stream, byte[] buffer,
        CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken);
            if (read == 0) break;
            total += read;
        }
        return total;
    }
}
