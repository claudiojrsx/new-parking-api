using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class PlaceEventRepository(ParkingDbContext db) : IPlaceEventRepository
{
    public async Task<IReadOnlyList<PlaceEvent>> ListByLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        await db.PlaceEvents
            .Where(e => e.ParkingLotId == parkingLotId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PlaceEvent>>>
        ListByLotsAsync(IReadOnlyCollection<Guid> parkingLotIds, bool onlyActive,
            CancellationToken cancellationToken = default)
    {
        if (parkingLotIds.Count == 0)
            return new Dictionary<Guid, IReadOnlyList<PlaceEvent>>();

        // Uma consulta para todos os lotes (sem N+1 nos cards). No
        // caminho público, onlyActive filtra no banco: evento pausado
        // nem é carregado.
        var events = await db.PlaceEvents
            .AsNoTracking()
            .Where(e => parkingLotIds.Contains(e.ParkingLotId)
                        && (!onlyActive || e.IsActive))
            .ToListAsync(cancellationToken);

        return events
            .GroupBy(e => e.ParkingLotId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<PlaceEvent>)g.ToList());
    }

    public void Add(PlaceEvent placeEvent) =>
        db.PlaceEvents.Add(placeEvent);

    public void Remove(PlaceEvent placeEvent) =>
        db.PlaceEvents.Remove(placeEvent);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
