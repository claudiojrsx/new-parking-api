using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class NotificationRepository(ParkingDbContext db) : INotificationRepository
{
    public async Task<IReadOnlyList<UserNotification>> ListByUserAsync(
        Guid userId, int take, CancellationToken cancellationToken = default) =>
        await db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountUnreadAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        db.UserNotifications.CountAsync(
            n => n.UserId == userId && n.ReadAtUtc == null, cancellationToken);

    public Task<UserNotification?> GetByIdForUserAsync(Guid id, Guid userId,
        CancellationToken cancellationToken = default) =>
        db.UserNotifications.FirstOrDefaultAsync(
            n => n.Id == id && n.UserId == userId, cancellationToken);

    public async Task MarkAllReadAsync(Guid userId, DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        await db.UserNotifications
            .Where(n => n.UserId == userId && n.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(n => n.ReadAtUtc,
                    DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)),
                cancellationToken);

    public void AddRange(IEnumerable<UserNotification> notifications) =>
        db.UserNotifications.AddRange(notifications);

    public async Task<IReadOnlyList<Guid>> ListCouponRecipientIdsAsync(Guid placeId,
        Guid excludeUserId, string dedupeKey,
        CancellationToken cancellationToken = default) =>
        await db.UserFavorites
            .AsNoTracking()
            .Where(f => f.ParkingLotId == placeId && f.UserId != excludeUserId)
            .Join(db.Users.AsNoTracking(),
                favorite => favorite.UserId, user => user.Id,
                (favorite, user) => user)
            .Where(user => user.NotifyCoupons && !user.IsBlocked)
            .Where(user => !db.UserNotifications.Any(
                n => n.UserId == user.Id && n.DedupeKey == dedupeKey))
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListEventRecipientIdsAsync(Guid placeId,
        Guid excludeUserId, string dedupeKey,
        CancellationToken cancellationToken = default) =>
        await db.UserFavorites
            .AsNoTracking()
            .Where(f => f.ParkingLotId == placeId && f.UserId != excludeUserId)
            .Join(db.Users.AsNoTracking(),
                favorite => favorite.UserId, user => user.Id,
                (favorite, user) => user)
            .Where(user => user.NotifyEvents && !user.IsBlocked)
            .Where(user => !db.UserNotifications.Any(
                n => n.UserId == user.Id && n.DedupeKey == dedupeKey))
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListMovementRecipientIdsAsync(Guid placeId,
        Guid excludeUserId, string type, DateTime sinceUtc,
        CancellationToken cancellationToken = default) =>
        await db.UserFavorites
            .AsNoTracking()
            .Where(f => f.ParkingLotId == placeId && f.UserId != excludeUserId)
            .Join(db.Users.AsNoTracking(),
                favorite => favorite.UserId, user => user.Id,
                (favorite, user) => user)
            .Where(user => user.NotifyMovement && !user.IsBlocked)
            .Where(user => !db.UserNotifications.Any(
                n => n.UserId == user.Id && n.Type == type
                     && n.PlaceId == placeId && n.CreatedAtUtc > sinceUtc))
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListAdminRecipientIdsAsync(
        IReadOnlyCollection<string> adminEmails, Guid excludeUserId,
        string dedupeKey, CancellationToken cancellationToken = default)
    {
        if (adminEmails.Count == 0)
            return [];
        return await db.Users
            .AsNoTracking()
            .Where(user => adminEmails.Contains(user.Email)
                           && user.Id != excludeUserId
                           && user.NotifyAdmin && !user.IsBlocked)
            .Where(user => !db.UserNotifications.Any(
                n => n.UserId == user.Id && n.DedupeKey == dedupeKey))
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CouponClaim>> ListExpiringClaimsAsync(
        Guid userId, DateTime nowUtc, DateTime untilUtc,
        CancellationToken cancellationToken = default) =>
        await db.CouponClaims
            .AsNoTracking()
            .Include(c => c.Campaign)
            .Include(c => c.ParkingLot)
            .Where(c => c.UserId == userId && c.RedeemedAtUtc == null
                        && c.Campaign!.EndsAtUtc > nowUtc
                        && c.Campaign.EndsAtUtc <= untilUtc)
            .OrderBy(c => c.Campaign!.EndsAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> ListExistingDedupeKeysAsync(Guid userId,
        IReadOnlyCollection<string> dedupeKeys,
        CancellationToken cancellationToken = default)
    {
        if (dedupeKeys.Count == 0)
            return [];
        return await db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId && n.DedupeKey != null
                        && dedupeKeys.Contains(n.DedupeKey))
            .Select(n => n.DedupeKey!)
            .ToListAsync(cancellationToken);
    }

    public async Task DeleteReadOlderThanAsync(Guid userId, DateTime readBeforeUtc,
        CancellationToken cancellationToken = default) =>
        await db.UserNotifications
            .Where(n => n.UserId == userId && n.ReadAtUtc != null
                        && n.ReadAtUtc < readBeforeUtc)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task TrimToLatestAsync(Guid userId, int keep,
        CancellationToken cancellationToken = default)
    {
        var excessIds = await db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Skip(keep)
            .Select(n => n.Id)
            .ToListAsync(cancellationToken);
        if (excessIds.Count == 0)
            return;
        await db.UserNotifications
            .Where(n => excessIds.Contains(n.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);

    public async Task<bool> TrySaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Outro fluxo gerou o mesmo aviso (dedupe) ao mesmo tempo:
            // limpa o tracker para a gravação recusada não envenenar as
            // próximas consultas/gravações da requisição.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    // Mesmo reconhecimento de violação de índice único do CouponRepository:
    // Postgres 23505, SQL Server 2601/2627 — sem referenciar os providers.
    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        for (Exception? inner = exception; inner is not null; inner = inner.InnerException)
        {
            var type = inner.GetType();
            if (type.GetProperty("SqlState")?.GetValue(inner) as string == "23505")
                return true;
            if (type.GetProperty("Number")?.GetValue(inner) is int number
                && number is 2601 or 2627)
                return true;
        }
        return false;
    }
}
