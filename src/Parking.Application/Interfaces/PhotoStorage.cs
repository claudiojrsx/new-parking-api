namespace Parking.Application.Interfaces;

/// <summary>
/// Guarda uma foto da galeria de um estacionamento e devolve o caminho público
/// relativo (ex.: /uploads/parking-lots/{id}/{guid}.jpg), que é o que fica
/// salvo em ParkingLotPhoto.Url (e na capa, ParkingLot.PhotoUrl). Hoje a implementação grava em disco local
/// (wwwroot/uploads); em produção, trocar por storage de objetos (S3/Azure
/// Blob) sem mudar a Application.
/// </summary>
public interface IPhotoStorage
{
    /// <summary>Salva o arquivo e retorna o caminho público relativo.</summary>
    Task<string> SaveAsync(Guid parkingLotId, Stream content, string extension,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Apaga o arquivo apontado pelo caminho público. Ignora silenciosamente
    /// caminhos que não são de upload nosso (ex.: URL externa antiga) e
    /// arquivos que já não existem.
    /// </summary>
    void Delete(string? publicPath);
}
