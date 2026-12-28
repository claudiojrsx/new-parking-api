using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Uma foto da galeria de um estacionamento (até 8 por lote, ordenadas por
/// <see cref="SortOrder"/>). A primeira da ordem é a foto de capa: o
/// <see cref="ParkingLot.PhotoUrl"/> é mantido sincronizado com ela para os
/// cards da busca e clientes antigos continuarem funcionando sem mudar.
///
/// <see cref="Url"/> é o caminho público relativo do upload
/// (/uploads/parking-lots/{id}/{guid}.ext no Local; absoluta do
/// bucket, mesmo caminho de chave, no S3).
/// </summary>
public class ParkingLotPhoto
{
    private ParkingLotPhoto() { } // EF Core

    private ParkingLotPhoto(Guid parkingLotId, string url, int sortOrder, DateTime createdAtUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Url = url;
        SortOrder = sortOrder;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>URL pública da foto (relativa /uploads/... ou absoluta do bucket).</summary>
    public string Url { get; private set; } = string.Empty;
    /// <summary>Posição na galeria (0 = capa). Sem buracos: reordenar/excluir renumera.</summary>
    public int SortOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public static ParkingLotPhoto Create(Guid parkingLotId, string url, int sortOrder,
        DateTime createdAtUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Estacionamento é obrigatório.");
        if (string.IsNullOrWhiteSpace(url))
            throw new DomainException("URL da foto é obrigatória.");
        if (sortOrder < 0)
            throw new DomainException("Ordem da foto não pode ser negativa.");

        return new ParkingLotPhoto(parkingLotId, url.Trim(), sortOrder,
            DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc));
    }

    /// <summary>Troca o arquivo da foto mantendo a posição (atalho legado da capa).</summary>
    public void ReplaceUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new DomainException("URL da foto é obrigatória.");
        Url = url.Trim();
    }

    /// <summary>Move a foto para outra posição da galeria.</summary>
    public void SetSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
            throw new DomainException("Ordem da foto não pode ser negativa.");
        SortOrder = sortOrder;
    }
}
