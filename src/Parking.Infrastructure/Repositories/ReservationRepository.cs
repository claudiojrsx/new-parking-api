using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class ReservationRepository(ParkingDbContext db) : IReservationRepository
{
    public Task<Reservation?> GetByIdAsync(Guid id,
        CancellationToken cancellationToken = default) =>
        db.Reservations
            .Include(r => r.ParkingLot)
            .Include(r => r.User)
            .Include(r => r.Services)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Reservation>> ListByUserAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        await db.Reservations
            .Include(r => r.ParkingLot)
            .Include(r => r.Services)
            .Where(r => r.UserId == userId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Reservation>> ListByLotAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default) =>
        await db.Reservations
            .Include(r => r.ParkingLot)
            .Include(r => r.User)
            .Include(r => r.Services)
            .Where(r => r.ParkingLotId == parkingLotId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Reservation>> ListByOwnerAsync(
        Guid ownerId, CancellationToken cancellationToken = default) =>
        await db.Reservations
            .Include(r => r.ParkingLot)
            .Include(r => r.User)
            .Include(r => r.Services)
            .Where(r => r.ParkingLot!.OwnerId == ownerId
                        && r.ParkingLot.IsActive)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Reservation>> ListOverlappingAsync(
        Guid parkingLotId, DateTime startsAtUtc, DateTime endsAtUtc,
        DateTime nowUtc, CancellationToken cancellationToken = default) =>
        await db.Reservations
            .AsNoTracking()
            .Where(r => r.ParkingLotId == parkingLotId
                        && r.StartsAtUtc < endsAtUtc
                        && r.EndsAtUtc > startsAtUtc
                        && (r.Status == Reservation.StatusConfirmed
                            // Pendente expirada (início já passado) não
                            // consome capacidade, mesmo antes de a
                            // expiração preguiçosa persistir.
                            || (r.Status == Reservation.StatusPending
                                && r.StartsAtUtc > nowUtc)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> PendingCountsByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (parkingLotIds.Count == 0)
            return new Dictionary<Guid, int>();

        // Uma consulta agrupada para todos os locais (badge do dono,
        // sem N+1): pendente não expirada = aguardando decisão.
        var rows = await db.Reservations
            .AsNoTracking()
            .Where(r => parkingLotIds.Contains(r.ParkingLotId)
                        && r.Status == Reservation.StatusPending
                        && r.StartsAtUtc > nowUtc)
            .GroupBy(r => r.ParkingLotId)
            .Select(g => new { ParkingLotId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ParkingLotId, r => r.Count);
    }

    public Task<int> CountPendingAsync(DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        db.Reservations.CountAsync(
            r => r.Status == Reservation.StatusPending
                 && r.StartsAtUtc > nowUtc,
            cancellationToken);

    public async Task<IReadOnlyList<Reservation>>
        ListConfirmedStudioStartingBetweenAsync(Guid userId, DateTime fromUtc,
            DateTime toUtc, CancellationToken cancellationToken = default) =>
        await db.Reservations
            .AsNoTracking()
            .Include(r => r.ParkingLot)
            .Include(r => r.Services)
            .Where(r => r.UserId == userId
                        && r.Status == Reservation.StatusConfirmed
                        && r.ServiceName != null
                        && r.StartsAtUtc > fromUtc
                        && r.StartsAtUtc <= toUtc)
            .OrderBy(r => r.StartsAtUtc)
            .ToListAsync(cancellationToken);

    public void Add(Reservation reservation) => db.Reservations.Add(reservation);

    public void AddServiceItem(ReservationServiceItem item) =>
        db.ReservationServices.Add(item);

    public async Task<bool> LockLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        // Lock da linha do local até o fim da transação: serializa os
        // pedidos simultâneos do mesmo local (capacidade) e as decisões
        // sobre as reservas dele, nos dois providers — mesmo padrão do
        // lock de campanha dos cupons. O SQL é fixo (só o id vai como
        // parâmetro) e a tabela é a do modelo.
        var isPostgres = db.Database.ProviderName?.Contains(
            "Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        // A coluna volta como "Value": é o nome que o SqlQueryRaw escalar espera.
        var sql = isPostgres
            ? "SELECT \"Id\" AS \"Value\" FROM \"ParkingLots\" WHERE \"Id\" = {0} FOR UPDATE"
            : "SELECT [Id] AS [Value] FROM [ParkingLots] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}";
        var ids = await db.Database
            .SqlQueryRaw<Guid>(sql, parkingLotId)
            .ToListAsync(cancellationToken);
        return ids.Count > 0;
    }

    public async Task ReloadAsync(Reservation reservation,
        CancellationToken cancellationToken = default) =>
        await db.Entry(reservation).ReloadAsync(cancellationToken);

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work,
        CancellationToken cancellationToken = default)
    {
        // Já dentro de uma transação (não acontece hoje): só executa.
        if (db.Database.CurrentTransaction is not null)
            return await work();

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await work();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
