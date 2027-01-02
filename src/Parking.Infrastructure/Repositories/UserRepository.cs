using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class UserRepository(ParkingDbContext db) : IUserRepository
{
    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

    public Task<User?> GetByGoogleSubjectAsync(string subject, CancellationToken cancellationToken = default) =>
        db.Users.FirstOrDefaultAsync(u => u.GoogleSubject == subject, cancellationToken);

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task AddAsync(User user, CancellationToken cancellationToken = default) =>
        await db.Users.AddAsync(user, cancellationToken);

    public void Remove(User user) => db.Users.Remove(user);

    public async Task InTransactionAsync(Func<Task> work,
        CancellationToken cancellationToken = default)
    {
        // Já dentro de uma transação: só executa (mesmo padrão dos cupons).
        if (db.Database.CurrentTransaction is not null)
        {
            await work();
            return;
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await work();
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyList<User>> ListForAdminAsync(string? search,
        CancellationToken cancellationToken = default)
    {
        var users = await db.Users.AsNoTracking()
            .OrderBy(u => u.Name)
            .ToListAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(search)) return users;
        var term = search.Trim();
        return users.Where(u =>
                u.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                u.Email.Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public Task<int> CountAllAsync(CancellationToken cancellationToken = default) =>
        db.Users.CountAsync(cancellationToken);

    public async Task<IReadOnlyList<User>> ListOwnerRequestsAsync(
        OwnerAccessStatus status, CancellationToken cancellationToken = default) =>
        await db.Users.AsNoTracking()
            .Where(u => u.OwnerAccessStatus == status
                && u.OwnerRequestedAtUtc != null)
            .OrderBy(u => u.OwnerRequestedAtUtc)
            .ThenBy(u => u.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<int> CountPendingOwnerRequestsAsync(
        CancellationToken cancellationToken = default) =>
        db.Users.CountAsync(
            u => u.OwnerAccessStatus == OwnerAccessStatus.Pending,
            cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListPendingOwnerRequestIdsAsync(
        int take, CancellationToken cancellationToken = default) =>
        await db.Users.AsNoTracking()
            .Where(u => u.OwnerAccessStatus == OwnerAccessStatus.Pending
                && u.OwnerRequestedAtUtc != null)
            .OrderBy(u => u.OwnerRequestedAtUtc)
            .ThenBy(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Take(take)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

    public Task<int> CountOwnerRequestsAsync(OwnerAccessStatus status,
        CancellationToken cancellationToken = default) =>
        db.Users.CountAsync(
            u => u.OwnerAccessStatus == status
                && u.OwnerRequestedAtUtc != null,
            cancellationToken);

    public void ClearChangeTracker() => db.ChangeTracker.Clear();
}
