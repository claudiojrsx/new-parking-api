using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class ParkingLotEventRepository(ParkingDbContext db) : IParkingLotEventRepository
{
    public async Task<IReadOnlyList<Guid>> ListActiveIdsAsync(IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default) =>
        await db.ParkingLots
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.IsActive && p.ApprovalStatus == PlaceApprovalStatus.Approved)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

    public async Task AddRangeAsync(IEnumerable<ParkingLotEvent> events,
        CancellationToken cancellationToken = default) =>
        await db.ParkingLotEvents.AddRangeAsync(events, cancellationToken);

    public async Task<IReadOnlyList<ParkingLotEvent>> ListByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, DateTime fromUtc, DateTime toUtc,
        CancellationToken cancellationToken = default) =>
        await db.ParkingLotEvents
            .AsNoTracking()
            .Where(e => parkingLotIds.Contains(e.ParkingLotId)
                        && e.OccurredAtUtc >= fromUtc && e.OccurredAtUtc < toUtc)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
