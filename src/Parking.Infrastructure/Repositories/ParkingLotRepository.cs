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
            .Include(p => p.Photos.OrderBy(photo => photo.SortOrder))
            .Where(p => p.OwnerId == ownerId && p.IsActive)
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);

    public Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ParkingLots
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Include(p => p.Photos.OrderBy(photo => photo.SortOrder))
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ParkingLot>> ListActiveAsync(bool onlyAvailable,
        CancellationToken cancellationToken = default) =>
        await db.ParkingLots
            .AsNoTracking()
            // Split query: sem ele, o JOIN fotos x horários multiplica
            // as linhas (explosão cartesiana) e a transferência do
            // Neon estoura a cada busca pública.
            .AsSplitQuery()
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Include(p => p.Photos.OrderBy(photo => photo.SortOrder))
            .Where(p => p.IsActive && p.ApprovalStatus == PlaceApprovalStatus.Approved)
            // "Só com vagas" = vaga CONFIRMADA: totalSpots = 0 (vagas
            // desconhecidas, availableSpots = 0) fica fora do filtro,
            // sem ser tratado como lotado em nenhum outro lugar.
            .Where(p => !onlyAvailable || (p.Availability != null && p.Availability.AvailableSpots > 0))
            .ToListAsync(cancellationToken);

    // Mapa de calor: projeção só das colunas do cálculo (sem Include
    // de fotos/horários/preços), só ativo+aprovado e só quem tem sinal
    // de movimento — movimento informado ou total de vagas conhecido.
    // O join com Availability é o da navegação 1-para-1 (LEFT JOIN:
    // local sem registro de vagas volta com os campos de vagas null).
    public async Task<IReadOnlyList<LiveMovementProjection>> ListPublicLiveMovementAsync(
        CancellationToken cancellationToken = default) =>
        await db.ParkingLots
            .AsNoTracking()
            .Where(p => p.IsActive && p.ApprovalStatus == PlaceApprovalStatus.Approved)
            .Where(p => p.LiveStatus != LiveStatus.Unknown
                || (p.Availability != null && p.Availability.TotalSpots > 0))
            .Select(p => new LiveMovementProjection(
                p.Id,
                p.Type,
                p.Latitude,
                p.Longitude,
                p.LiveStatus,
                p.LiveStatusUpdatedAt,
                p.Availability != null ? p.Availability.TotalSpots : null,
                p.Availability != null ? p.Availability.AvailableSpots : null,
                p.Availability != null ? p.Availability.UpdatedAt : null))
            .ToListAsync(cancellationToken);

    public Task<ParkingLot?> GetActiveByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ParkingLots
            .AsNoTracking()
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Include(p => p.Photos.OrderBy(photo => photo.SortOrder))
            .FirstOrDefaultAsync(p => p.Id == id && p.IsActive && p.ApprovalStatus == PlaceApprovalStatus.Approved, cancellationToken);

    public async Task<IReadOnlyList<ParkingLot>> ListActiveByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        await db.ParkingLots
            .AsNoTracking()
            .AsSplitQuery()
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Include(p => p.Photos.OrderBy(photo => photo.SortOrder))
            .Where(p => p.IsActive && p.ApprovalStatus == PlaceApprovalStatus.Approved && ids.Contains(p.Id))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ParkingLot>> ListForAdminAsync(
        PlaceApprovalStatus? status, string? search,
        CancellationToken cancellationToken = default)
    {
        var query = db.ParkingLots
            .Include(p => p.Owner)
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Include(p => p.Photos.OrderBy(photo => photo.SortOrder))
            .Where(p => p.IsActive);
        if (status is { } wanted)
            query = query.Where(p => p.ApprovalStatus == wanted);
        var lots = await query.ToListAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            lots = lots.Where(p =>
                    p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.Address.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (p.Neighborhood?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (p.Owner?.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (p.Owner?.Email.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();
        }
        // Fila primeiro: pendentes mais antigos no topo; resto, recentes.
        return lots
            .OrderBy(p => p.ApprovalStatus == PlaceApprovalStatus.Pending ? 0 : 1)
            .ThenBy(p => p.SubmittedAtUtc ?? p.CreatedAt)
            .ToList();
    }

    public Task<ParkingLot?> GetForAdminAsync(Guid id,
        CancellationToken cancellationToken = default) =>
        db.ParkingLots
            .Include(p => p.Owner)
            .Include(p => p.PriceTable)
            .Include(p => p.Availability)
            .Include(p => p.WeeklyHours)
            .Include(p => p.Photos.OrderBy(photo => photo.SortOrder))
            .FirstOrDefaultAsync(p => p.Id == id && p.IsActive, cancellationToken);

    public async Task<IReadOnlyDictionary<PlaceApprovalStatus, int>> CountByApprovalStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await db.ParkingLots.AsNoTracking()
            .Where(p => p.IsActive)
            .GroupBy(p => p.ApprovalStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Status, r => r.Count);
    }

    public async Task AddAsync(ParkingLot parkingLot, CancellationToken cancellationToken = default) =>
        await db.ParkingLots.AddAsync(parkingLot, cancellationToken);

    public void AddOpeningHours(IEnumerable<OpeningHour> openingHours) =>
        db.OpeningHours.AddRange(openingHours);

    public void AddPhotos(IEnumerable<ParkingLotPhoto> photos) =>
        db.ParkingLotPhotos.AddRange(photos);

    public void RemovePhoto(ParkingLotPhoto photo) =>
        db.ParkingLotPhotos.Remove(photo);

    public async Task<IReadOnlyList<ParkingLot>> ListAllByOwnerAsync(Guid ownerId,
        CancellationToken cancellationToken = default) =>
        await db.ParkingLots
            .AsNoTracking()
            .Where(p => p.OwnerId == ownerId)
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);

    public Task<int> CountByOwnerAsync(Guid ownerId,
        CancellationToken cancellationToken = default) =>
        db.ParkingLots.CountAsync(p => p.OwnerId == ownerId, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListExistingIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return [];
        return await db.ParkingLots
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> HardDeleteWithChildrenAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        // Caminhos das fotos antes de apagar (galeria, capa legada e
        // itens do cardápio): quem chama apaga os arquivos após o commit.
        var photoUrls = new List<string>();
        photoUrls.AddRange(await db.ParkingLotPhotos
            .AsNoTracking()
            .Where(photo => photo.ParkingLotId == parkingLotId)
            .Select(photo => photo.Url)
            .ToListAsync(cancellationToken));
        photoUrls.AddRange(await db.MenuItems
            .AsNoTracking()
            .Where(item => item.ParkingLotId == parkingLotId && item.PhotoUrl != null)
            .Select(item => item.PhotoUrl!)
            .ToListAsync(cancellationToken));
        var coverUrl = await db.ParkingLots
            .AsNoTracking()
            .Where(p => p.Id == parkingLotId)
            .Select(p => p.PhotoUrl)
            .FirstOrDefaultAsync(cancellationToken);
        if (coverUrl is not null)
            photoUrls.Add(coverUrl);

        // Filhos primeiro, em ordem segura para as FKs Restrict
        // (CouponClaim.ParkingLotId e MenuItem.ParkingLotId) nos dois
        // providers — depender só da cascata esbarraria nelas. Deletes
        // em massa (ExecuteDelete) dentro da transação de quem chama:
        // ou apaga o local inteiro, ou nada.
        await db.CouponClaims
            .Where(c => c.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.CouponCampaigns
            .Where(c => c.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        // Agenda do estúdio antes do cardápio/profissionais: reservas
        // (FK Restrict do serviço/profissional no SQL Server),
        // bloqueios (Restrict do profissional) e profissionais
        // (vínculos/jornada caem em cascata; o join é Restrict do
        // serviço, então profissional sai antes do item).
        await db.Reservations
            .Where(reservation => reservation.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        // Comanda digital: pedidos (itens caem em cascata), sessões de
        // validação, mesas e configuração do local.
        await db.MenuOrders
            .Where(order => order.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.MenuOrderValidations
            .Where(validation => validation.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.MenuOrderTables
            .Where(table => table.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.MenuOrderSettings
            .Where(settings => settings.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.StudioTimeBlocks
            .Where(block => block.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.StudioProfessionals
            .Where(professional => professional.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.MenuItems
            .Where(item => item.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.MenuCategories
            .Where(category => category.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.Reviews
            .Where(r => r.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.ParkingLotEvents
            .Where(e => e.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.PlaceCameras
            .Where(camera => camera.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.PlaceEvents
            .Where(placeEvent => placeEvent.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.ParkingLotPhotos
            .Where(photo => photo.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.OpeningHours
            .Where(hour => hour.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.PriceTables
            .Where(table => table.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.Availabilities
            .Where(availability => availability.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.UserFavorites
            .Where(favorite => favorite.ParkingLotId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        // Avisos da central sobre este local (a FK também é cascata;
        // apagar explícito mantém o desenho dos outros filhos).
        await db.UserNotifications
            .Where(notification => notification.PlaceId == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.ParkingLots
            .Where(p => p.Id == parkingLotId)
            .ExecuteDeleteAsync(cancellationToken);

        return photoUrls.Distinct().ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListPendingPlaceIdsForAdminAsync(
        int take, CancellationToken cancellationToken = default) =>
        await db.ParkingLots.AsNoTracking()
            .Where(p => p.IsActive
                && p.ApprovalStatus == PlaceApprovalStatus.Pending)
            .OrderBy(p => p.SubmittedAtUtc ?? p.CreatedAt)
            .ThenBy(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .Take(take)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

    public Task<ParkingLot?> GetForAdminApprovalAsync(Guid id,
        CancellationToken cancellationToken = default) =>
        db.ParkingLots
            .Include(p => p.Owner)
            .FirstOrDefaultAsync(p => p.Id == id && p.IsActive, cancellationToken);

    public void ClearChangeTracker() => db.ChangeTracker.Clear();

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
