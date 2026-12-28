using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class PointsRepository(ParkingDbContext db) : IPointsRepository
{
    public async Task<IReadOnlyList<PointTransaction>> ListByUserAsync(Guid userId,
        int? take = null, CancellationToken cancellationToken = default)
    {
        var query = db.PointTransactions
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ThenByDescending(t => t.Id)
            .AsQueryable();
        if (take is { } limit)
            query = query.Take(limit);
        return await query.ToListAsync(cancellationToken);
    }

    public void Add(PointTransaction transaction) =>
        db.PointTransactions.Add(transaction);

    public async Task<bool> LockUserAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        // Lock da linha do usuário até o fim da transação: serializa
        // crédito/débito de pontos da mesma conta nos dois providers,
        // no mesmo padrão do lock de campanha (CouponRepository). Quem
        // chama já travou a campanha antes — sempre campanha -> usuário,
        // para duas operações simultâneas não se travarem em ordem
        // inversa. O SQL é fixo (só o id vai como parâmetro).
        var isPostgres = db.Database.ProviderName?.Contains(
            "Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        // A coluna volta como "Value": é o nome que o SqlQueryRaw escalar espera.
        var sql = isPostgres
            ? "SELECT \"Id\" AS \"Value\" FROM \"Users\" WHERE \"Id\" = {0} FOR UPDATE"
            : "SELECT [Id] AS [Value] FROM [Users] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}";
        var ids = await db.Database
            .SqlQueryRaw<Guid>(sql, userId)
            .ToListAsync(cancellationToken);
        return ids.Count > 0;
    }

    public async Task<User?> ReloadUserAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        // A conta pode já estar no tracker com o saldo de antes do lock
        // (lida no começo da requisição): recarrega do banco para o
        // crédito/débito partir do saldo que quem estava na frente na
        // fila acabou de gravar. Sem tracker, lê rastreada agora.
        var tracked = db.Users.Local.FirstOrDefault(u => u.Id == userId);
        if (tracked is null)
            return await db.Users.FirstOrDefaultAsync(
                u => u.Id == userId, cancellationToken);
        var entry = db.Entry(tracked);
        await entry.ReloadAsync(cancellationToken);
        // Linha sumiu (conta excluída em corrida): o Reload desanexa.
        return entry.State == EntityState.Detached ? null : tracked;
    }

    public async Task<IReadOnlyList<CouponCampaign>> ListRewardCampaignsAsync(
        DateTime nowUtc, CancellationToken cancellationToken = default) =>
        await db.CouponCampaigns
            .AsNoTracking()
            .Include(c => c.ParkingLot)
            .Where(c => c.PointsCost != null && c.PointsCost > 0 && c.IsActive
                        && (c.StartsAtUtc == null || c.StartsAtUtc <= nowUtc)
                        && c.EndsAtUtc > nowUtc
                        && c.ParkingLot!.IsActive
                        && c.ParkingLot.ApprovalStatus == PlaceApprovalStatus.Approved)
            .OrderBy(c => c.PointsCost)
            .ThenBy(c => c.EndsAtUtc)
            .ThenBy(c => c.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<long> TotalInCirculationAsync(
        CancellationToken cancellationToken = default) =>
        db.Users.SumAsync(u => (long)u.PointsBalance, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
