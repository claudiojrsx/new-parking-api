using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class PasswordResetTokenRepository(ParkingDbContext db) : IPasswordResetTokenRepository
{
    public Task<PasswordResetToken?> GetByTokenHashAsync(string tokenHash,
        CancellationToken cancellationToken = default) =>
        db.PasswordResetTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<PasswordResetToken>> ListPendingByUserAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        await db.PasswordResetTokens
            .Where(t => t.UserId == userId && t.UsedAt == null && t.InvalidatedAt == null)
            .ToListAsync(cancellationToken);

    public Task<int> CountCreatedByUserSinceAsync(Guid userId, DateTime sinceUtc,
        CancellationToken cancellationToken = default) =>
        db.PasswordResetTokens.CountAsync(
            t => t.UserId == userId && t.CreatedAt >= sinceUtc, cancellationToken);

    public async Task AddAsync(PasswordResetToken token, CancellationToken cancellationToken = default) =>
        await db.PasswordResetTokens.AddAsync(token, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
