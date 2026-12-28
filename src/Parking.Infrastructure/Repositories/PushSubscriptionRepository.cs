using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class PushSubscriptionRepository(ParkingDbContext db)
    : IPushSubscriptionRepository
{
    public Task<PushSubscription?> GetByEndpointHashAsync(string endpointHash,
        CancellationToken cancellationToken = default) =>
        db.PushSubscriptions.FirstOrDefaultAsync(
            s => s.EndpointHash == endpointHash, cancellationToken);

    public async Task<IReadOnlyList<PushSubscription>> ListByUserAsync(
        Guid userId, CancellationToken cancellationToken = default) =>
        await db.PushSubscriptions
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.LastUsedAtUtc)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public void Add(PushSubscription subscription) =>
        db.PushSubscriptions.Add(subscription);

    public void Remove(PushSubscription subscription) =>
        db.PushSubscriptions.Remove(subscription);

    public void RemoveRange(IEnumerable<PushSubscription> subscriptions) =>
        db.PushSubscriptions.RemoveRange(subscriptions);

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
            // Outro registro do mesmo endpoint venceu a corrida: limpa o
            // tracker para a gravação recusada não envenenar a releitura.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    // Mesmo reconhecimento de violação de índice único dos outros
    // repositórios: Postgres 23505, SQL Server 2601/2627 — sem
    // referenciar os providers.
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
