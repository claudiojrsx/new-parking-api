using Microsoft.EntityFrameworkCore;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class CouponRepository(ParkingDbContext db) : ICouponRepository
{
    public async Task<IReadOnlyList<CouponCampaign>> ListCampaignsByLotAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default) =>
        await db.CouponCampaigns
            .Where(c => c.ParkingLotId == parkingLotId)
            .OrderByDescending(c => c.CreatedAtUtc)
            .ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

    public Task<CouponCampaign?> GetCampaignByIdAsync(Guid id,
        CancellationToken cancellationToken = default) =>
        db.CouponCampaigns.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CouponCampaign>> ListPublicCampaignsAsync(
        Guid parkingLotId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        await db.CouponCampaigns
            .AsNoTracking()
            .Where(c => c.ParkingLotId == parkingLotId && c.IsActive
                        && (c.StartsAtUtc == null || c.StartsAtUtc <= nowUtc)
                        && c.EndsAtUtc > nowUtc)
            .OrderBy(c => c.EndsAtUtc)
            .ThenBy(c => c.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, CouponCampaignCounts>>
        CountsByCampaignsAsync(IReadOnlyCollection<Guid> campaignIds,
            CancellationToken cancellationToken = default)
    {
        if (campaignIds.Count == 0)
            return new Dictionary<Guid, CouponCampaignCounts>();

        // Uma consulta agrupada para todas as campanhas (sem N+1).
        var rows = await db.CouponClaims
            .AsNoTracking()
            .Where(c => campaignIds.Contains(c.CampaignId))
            .GroupBy(c => c.CampaignId)
            .Select(g => new
            {
                CampaignId = g.Key,
                Claimed = g.Count(),
                Redeemed = g.Count(c => c.RedeemedAtUtc != null),
            })
            .ToListAsync(cancellationToken);

        // Pontos de fidelidade já emitidos por cupons validados de cada
        // campanha (área do dono), em outra consulta agrupada só.
        var pointsRows = await db.PointTransactions
            .AsNoTracking()
            .Where(t => t.CampaignId != null
                        && campaignIds.Contains(t.CampaignId.Value)
                        && t.Type == PointTransaction.TypeEarn)
            .GroupBy(t => t.CampaignId!.Value)
            .Select(g => new { CampaignId = g.Key, Points = g.Sum(t => t.Points) })
            .ToListAsync(cancellationToken);
        var pointsByCampaign = pointsRows.ToDictionary(
            r => r.CampaignId, r => r.Points);

        var result = rows.ToDictionary(
            r => r.CampaignId,
            r => new CouponCampaignCounts(r.Claimed, r.Redeemed,
                pointsByCampaign.GetValueOrDefault(r.CampaignId)));
        // Campanha sem cupom pego mas com ponto emitido não existe na
        // prática (ponto nasce de cupom validado); mesmo assim, não
        // perde o número se o claim tiver sido excluído depois.
        foreach (var (campaignId, points) in pointsByCampaign)
            result.TryAdd(campaignId, new CouponCampaignCounts(0, 0, points));
        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, int>> AvailableCountsByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (parkingLotIds.Count == 0)
            return new Dictionary<Guid, int>();

        // Uma consulta agrupada para todos os lotes (hasCoupon/couponCount
        // dos cards, sem N+1): campanha pegável = ativa, na janela e com
        // pegos abaixo do limite (ou sem limite).
        var rows = await db.CouponCampaigns
            .AsNoTracking()
            .Where(c => parkingLotIds.Contains(c.ParkingLotId) && c.IsActive
                        && (c.StartsAtUtc == null || c.StartsAtUtc <= nowUtc)
                        && c.EndsAtUtc > nowUtc
                        && (c.UsageLimit == null
                            || db.CouponClaims.Count(claim => claim.CampaignId == c.Id)
                               < c.UsageLimit))
            .GroupBy(c => c.ParkingLotId)
            .Select(g => new { ParkingLotId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ParkingLotId, r => r.Count);
    }

    public Task<CouponClaim?> GetClaimByCampaignAndTokenHashAsync(Guid campaignId,
        string deviceTokenHash, CancellationToken cancellationToken = default) =>
        db.CouponClaims.FirstOrDefaultAsync(
            c => c.CampaignId == campaignId && c.DeviceTokenHash == deviceTokenHash,
            cancellationToken);

    public async Task<CouponClaim?> GetClaimByCodeAsync(string code, bool tracked = false,
        CancellationToken cancellationToken = default)
    {
        var query = db.CouponClaims
            .Include(c => c.Campaign)
            .Include(c => c.ParkingLot)
            .AsQueryable();
        if (!tracked)
            query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(c => c.Code == code, cancellationToken);
    }

    public async Task<IReadOnlyList<CouponClaim>> ListClaimsByCodesAsync(
        IReadOnlyCollection<string> codes, CancellationToken cancellationToken = default)
    {
        if (codes.Count == 0)
            return [];
        return await db.CouponClaims
            .AsNoTracking()
            .Include(c => c.Campaign)
            .Include(c => c.ParkingLot)
            .Where(c => codes.Contains(c.Code))
            .ToListAsync(cancellationToken);
    }

    public Task<CouponClaim?> GetClaimByCampaignAndUserAsync(Guid campaignId,
        Guid userId, CancellationToken cancellationToken = default) =>
        db.CouponClaims.FirstOrDefaultAsync(
            c => c.CampaignId == campaignId && c.UserId == userId,
            cancellationToken);

    public async Task<IReadOnlyList<CouponClaim>> ListClaimsByUserAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        await db.CouponClaims
            .AsNoTracking()
            .Include(c => c.Campaign)
            .Include(c => c.ParkingLot)
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.ClaimedAtUtc)
            .ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CouponClaim>> ListClaimsByDeviceTokenHashAsync(
        string deviceTokenHash, CancellationToken cancellationToken = default) =>
        await db.CouponClaims
            .Include(c => c.Campaign)
            .Where(c => c.DeviceTokenHash == deviceTokenHash)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CouponClaim>> ListTrackedClaimsByUserAsync(
        Guid userId, CancellationToken cancellationToken = default) =>
        await db.CouponClaims
            .Where(c => c.UserId == userId)
            .ToListAsync(cancellationToken);

    public Task<int> CountClaimsByUserAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        db.CouponClaims.CountAsync(c => c.UserId == userId, cancellationToken);

    public void RemoveClaim(CouponClaim claim) => db.CouponClaims.Remove(claim);

    public Task<int> CountClaimsAsync(Guid campaignId,
        CancellationToken cancellationToken = default) =>
        db.CouponClaims.CountAsync(c => c.CampaignId == campaignId, cancellationToken);

    public Task<int> CountRedeemedAsync(Guid campaignId,
        CancellationToken cancellationToken = default) =>
        db.CouponClaims.CountAsync(
            c => c.CampaignId == campaignId && c.RedeemedAtUtc != null, cancellationToken);

    public void AddCampaign(CouponCampaign campaign) =>
        db.CouponCampaigns.Add(campaign);

    public void RemoveCampaign(CouponCampaign campaign) =>
        db.CouponCampaigns.Remove(campaign);

    public void AddClaim(CouponClaim claim) =>
        db.CouponClaims.Add(claim);

    public async Task<bool> LockCampaignAsync(Guid campaignId,
        CancellationToken cancellationToken = default)
    {
        // Lock da linha da campanha até o fim da transação: serializa
        // claim/validação da mesma campanha nos dois providers. O SQL é
        // fixo (só o id vai como parâmetro) e a tabela é a do modelo.
        var isPostgres = db.Database.ProviderName?.Contains(
            "Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        // A coluna volta como "Value": é o nome que o SqlQueryRaw escalar espera.
        var sql = isPostgres
            ? "SELECT \"Id\" AS \"Value\" FROM \"CouponCampaigns\" WHERE \"Id\" = {0} FOR UPDATE"
            : "SELECT [Id] AS [Value] FROM [CouponCampaigns] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}";
        var ids = await db.Database
            .SqlQueryRaw<Guid>(sql, campaignId)
            .ToListAsync(cancellationToken);
        return ids.Count > 0;
    }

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

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Limpa o tracker: as entidades da tentativa que falhou (claim,
            // evento, campanha lida) não podem vazar para a próxima, que
            // relê tudo dentro de uma transação nova.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<(int Claimed, int Redeemed)> TotalsAsync(
        CancellationToken cancellationToken = default)
    {
        var claimed = await db.CouponClaims.CountAsync(cancellationToken);
        var redeemed = await db.CouponClaims
            .CountAsync(c => c.RedeemedAtUtc != null, cancellationToken);
        return (claimed, redeemed);
    }

    /// <summary>
    /// Violação de índice único nos dois providers, sem depender do pacote
    /// de cada um: Postgres é o SqlState 23505; SQL Server são os números
    /// 2601/2627. Lidos por reflexão da exceção interna.
    /// </summary>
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
