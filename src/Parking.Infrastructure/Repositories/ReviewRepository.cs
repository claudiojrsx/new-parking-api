using Microsoft.EntityFrameworkCore;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class ReviewRepository(ParkingDbContext db) : IReviewRepository
{
    public Task<Review?> GetByLotAndTokenHashAsync(Guid parkingLotId, string reviewerTokenHash,
        CancellationToken cancellationToken = default) =>
        db.Reviews
            .Include(r => r.User) // authorAvatarUrl (null p/ anônima)
            .FirstOrDefaultAsync(
                r => r.ParkingLotId == parkingLotId && r.ReviewerTokenHash == reviewerTokenHash,
                cancellationToken);

    public Task<Review?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Reviews
            .Include(r => r.User) // authorAvatarUrl na moderação do dono
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Review>> ListByLotAsync(Guid parkingLotId, bool onlyVisible,
        int skip, int take, CancellationToken cancellationToken = default) =>
        await db.Reviews
            .AsNoTracking()
            .Include(r => r.User) // authorAvatarUrl (null p/ anônima)
            .Where(r => r.ParkingLotId == parkingLotId && (!onlyVisible || !r.IsHidden))
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<(int Visible, int Hidden, IReadOnlyDictionary<int, int> DistributionByRating)>
        CountByLotAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        var byRatingAndVisibility = await db.Reviews
            .AsNoTracking()
            .Where(r => r.ParkingLotId == parkingLotId)
            .GroupBy(r => new { r.Rating, r.IsHidden })
            .Select(g => new { g.Key.Rating, g.Key.IsHidden, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var distribution = byRatingAndVisibility
            .Where(g => !g.IsHidden)
            .ToDictionary(g => g.Rating, g => g.Count);
        return (
            byRatingAndVisibility.Where(g => !g.IsHidden).Sum(g => g.Count),
            byRatingAndVisibility.Where(g => g.IsHidden).Sum(g => g.Count),
            distribution);
    }

    public async Task<IReadOnlyDictionary<Guid, ReviewAggregate>> AggregatesByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, CancellationToken cancellationToken = default)
    {
        if (parkingLotIds.Count == 0)
            return new Dictionary<Guid, ReviewAggregate>();

        // Uma consulta agrupada para todos os lotes (sem N+1 nos cards).
        var rows = await db.Reviews
            .AsNoTracking()
            .Where(r => parkingLotIds.Contains(r.ParkingLotId) && !r.IsHidden)
            .GroupBy(r => r.ParkingLotId)
            .Select(g => new
            {
                ParkingLotId = g.Key,
                Average = g.Average(r => (double)r.Rating),
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            r => r.ParkingLotId,
            r => new ReviewAggregate(r.ParkingLotId, Math.Round(r.Average, 1), r.Count));
    }

    public Task<Review?> GetByLotAndUserAsync(Guid parkingLotId, Guid userId,
        CancellationToken cancellationToken = default) =>
        db.Reviews
            .Include(r => r.User)
            .FirstOrDefaultAsync(
                r => r.ParkingLotId == parkingLotId && r.UserId == userId,
                cancellationToken);

    public Task<Review?> GetByIdWithLotAsync(Guid id,
        CancellationToken cancellationToken = default) =>
        db.Reviews
            .Include(r => r.ParkingLot)
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Review>> ListByUserAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        await db.Reviews
            .Include(r => r.ParkingLot)
            .Include(r => r.User)
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken);

    public Task<int> CountByUserAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        db.Reviews.CountAsync(r => r.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<Review>> ListByTokenHashAsync(
        string reviewerTokenHash, CancellationToken cancellationToken = default) =>
        await db.Reviews
            .Where(r => r.ReviewerTokenHash == reviewerTokenHash)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(Review review, CancellationToken cancellationToken = default) =>
        await db.Reviews.AddAsync(review, cancellationToken);

    public void Remove(Review review) => db.Reviews.Remove(review);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
