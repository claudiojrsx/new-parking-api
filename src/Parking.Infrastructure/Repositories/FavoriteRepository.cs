using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class FavoriteRepository(ParkingDbContext db) : IFavoriteRepository
{
    public async Task<IReadOnlyList<UserFavorite>> ListByUserAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        await db.UserFavorites
            .Include(f => f.ParkingLot)
            .Where(f => f.UserId == userId)
            .OrderByDescending(f => f.CreatedAt)
            .ThenByDescending(f => f.Id)
            .ToListAsync(cancellationToken);

    public Task<UserFavorite?> GetAsync(Guid userId, Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        db.UserFavorites.FirstOrDefaultAsync(
            f => f.UserId == userId && f.ParkingLotId == parkingLotId,
            cancellationToken);

    public void Add(UserFavorite favorite) => db.UserFavorites.Add(favorite);

    public void Remove(UserFavorite favorite) => db.UserFavorites.Remove(favorite);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
