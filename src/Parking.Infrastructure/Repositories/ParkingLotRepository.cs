using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class ParkingLotRepository(ParkingDbContext db) : IParkingLotRepository
{
    public async Task<IReadOnlyList<ParkingLot>> ListByOwnerAsync(Guid ownerId,
        CancellationToken cancellationToken = default) =>
        await db.ParkingLots
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Where(p => p.OwnerId == ownerId && p.IsActive)
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);

    public Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ParkingLots
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ParkingLot>> ListActiveAsync(bool onlyAvailable,
        CancellationToken cancellationToken = default) =>
        await db.ParkingLots
            .AsNoTracking()
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Where(p => p.IsActive)
            .Where(p => !onlyAvailable || (p.Availability != null && p.Availability.AvailableSpots > 0))
            .ToListAsync(cancellationToken);

    public Task<ParkingLot?> GetActiveByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ParkingLots
            .AsNoTracking()
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .FirstOrDefaultAsync(p => p.Id == id && p.IsActive, cancellationToken);

    public async Task AddAsync(ParkingLot parkingLot, CancellationToken cancellationToken = default) =>
        await db.ParkingLots.AddAsync(parkingLot, cancellationToken);

    public void AddOpeningHours(IEnumerable<OpeningHour> openingHours) =>
        db.OpeningHours.AddRange(openingHours);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
