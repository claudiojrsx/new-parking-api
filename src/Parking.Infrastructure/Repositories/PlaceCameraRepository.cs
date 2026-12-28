using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class PlaceCameraRepository(ParkingDbContext db) : IPlaceCameraRepository
{
    public async Task<IReadOnlyList<PlaceCamera>> ListByLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        await db.PlaceCameras
            .Where(c => c.ParkingLotId == parkingLotId)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PlaceCamera>>>
        ListByLotsAsync(IReadOnlyCollection<Guid> parkingLotIds, bool onlyPublic,
            CancellationToken cancellationToken = default)
    {
        if (parkingLotIds.Count == 0)
            return new Dictionary<Guid, IReadOnlyList<PlaceCamera>>();

        // Uma consulta para todos os lotes (sem N+1 nos cards). No caminho
        // público, onlyPublic filtra no banco: câmera privada nem é
        // carregada, então a URL dela não tem como vazar no DTO público.
        var cameras = await db.PlaceCameras
            .AsNoTracking()
            .Where(c => parkingLotIds.Contains(c.ParkingLotId)
                        && (!onlyPublic || c.IsPublic))
            .OrderBy(c => c.SortOrder)
            .ToListAsync(cancellationToken);

        return cameras
            .GroupBy(c => c.ParkingLotId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<PlaceCamera>)g.OrderBy(c => c.SortOrder).ToList());
    }

    public void Add(PlaceCamera camera) =>
        db.PlaceCameras.Add(camera);

    public void Remove(PlaceCamera camera) =>
        db.PlaceCameras.Remove(camera);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
