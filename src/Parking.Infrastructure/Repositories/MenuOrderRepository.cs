using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class MenuOrderRepository(ParkingDbContext db) : IMenuOrderRepository
{
    public Task<MenuOrderSettings?> GetSettingsAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        db.MenuOrderSettings.FirstOrDefaultAsync(
            s => s.ParkingLotId == parkingLotId, cancellationToken);

    public void AddSettings(MenuOrderSettings settings) =>
        db.MenuOrderSettings.Add(settings);

    public async Task<IReadOnlyList<MenuOrderTable>> ListTablesAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default) =>
        await db.MenuOrderTables
            .Where(t => t.ParkingLotId == parkingLotId)
            .OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.Id)
            .ToListAsync(cancellationToken);

    public Task<MenuOrderTable?> GetTableAsync(Guid tableId,
        CancellationToken cancellationToken = default) =>
        db.MenuOrderTables.FirstOrDefaultAsync(
            t => t.Id == tableId, cancellationToken);

    public Task<MenuOrderTable?> GetActiveTableByTokenHashAsync(
        Guid parkingLotId, string tokenHash,
        CancellationToken cancellationToken = default) =>
        db.MenuOrderTables.FirstOrDefaultAsync(
            t => t.ParkingLotId == parkingLotId && t.IsActive
                 && t.TokenHash == tokenHash, cancellationToken);

    public Task<int> CountTablesAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        db.MenuOrderTables.CountAsync(
            t => t.ParkingLotId == parkingLotId, cancellationToken);

    public Task<bool> HasActiveTableAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        db.MenuOrderTables.AnyAsync(
            t => t.ParkingLotId == parkingLotId && t.IsActive,
            cancellationToken);

    public void AddTable(MenuOrderTable table) => db.MenuOrderTables.Add(table);

    public void RemoveTable(MenuOrderTable table) =>
        db.MenuOrderTables.Remove(table);

    public async Task<IReadOnlyList<MenuOrderValidation>> ListValidationsAsync(
        Guid userId, Guid parkingLotId, DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        await db.MenuOrderValidations
            .Where(v => v.UserId == userId && v.ParkingLotId == parkingLotId
                        && v.ExpiresAtUtc > nowUtc)
            .OrderByDescending(v => v.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public void AddValidation(MenuOrderValidation validation) =>
        db.MenuOrderValidations.Add(validation);

    public async Task RemoveValidationsOfTableAsync(Guid tableId,
        CancellationToken cancellationToken = default) =>
        await db.MenuOrderValidations
            .Where(v => v.TableId == tableId)
            .ExecuteDeleteAsync(cancellationToken);

    public Task<Reservation?> GetConfirmedReservationNowAsync(Guid userId,
        Guid parkingLotId, DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        db.Reservations
            .AsNoTracking()
            .Where(r => r.UserId == userId && r.ParkingLotId == parkingLotId
                        && r.Status == Reservation.StatusConfirmed
                        // Valendo agora: começa em até 30 min (chegou
                        // um pouco antes) e ainda não terminou. Reserva
                        // para mais tarde não libera pedir de casa.
                        && r.StartsAtUtc <= nowUtc.AddMinutes(30)
                        && r.EndsAtUtc > nowUtc)
            .OrderBy(r => r.StartsAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MenuItem>> LockMenuItemsAsync(
        Guid parkingLotId, IReadOnlyCollection<Guid> menuItemIds,
        CancellationToken cancellationToken = default)
    {
        // Trava as linhas dos itens em ordem de id (ordem fixa entre
        // transações = sem deadlock) e só então carrega rastreado: a
        // leitura já enxerga o saldo depois de quem estava na frente.
        // Mesmo desenho do lock do local, nos dois providers.
        var orderedIds = menuItemIds.Distinct().OrderBy(id => id).ToList();
        if (orderedIds.Count == 0)
            return [];
        var isPostgres = db.Database.ProviderName?.Contains(
            "Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        foreach (var itemId in orderedIds)
        {
            var sql = isPostgres
                ? "SELECT \"Id\" AS \"Value\" FROM \"MenuItems\" WHERE \"Id\" = {0} AND \"ParkingLotId\" = {1} FOR UPDATE"
                : "SELECT [Id] AS [Value] FROM [MenuItems] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0} AND [ParkingLotId] = {1}";
            await db.Database
                .SqlQueryRaw<Guid>(sql, itemId, parkingLotId)
                .ToListAsync(cancellationToken);
        }
        var items = await db.MenuItems
            .Where(i => i.ParkingLotId == parkingLotId
                        && orderedIds.Contains(i.Id))
            .ToListAsync(cancellationToken);
        // O contexto pode já rastrear algum item (ex.: devolução de
        // estoque depois de ler o pedido): recarrega para o saldo ser
        // o do banco travado, não o da cópia velha.
        foreach (var item in items)
            await db.Entry(item).ReloadAsync(cancellationToken);
        return items;
    }

    public async Task<IReadOnlyList<MenuItemOptionGroup>>
        ListOptionGroupsAsync(IReadOnlyCollection<Guid> menuItemIds,
            CancellationToken cancellationToken = default) =>
        await db.MenuItemOptionGroups
            .AsNoTracking()
            .Include(g => g.Options)
            .Where(g => menuItemIds.Contains(g.MenuItemId))
            .OrderBy(g => g.SortOrder)
            .ToListAsync(cancellationToken);

    public Task<bool> HasOrderableMenuItemAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        db.MenuItems.AnyAsync(
            i => i.ParkingLotId == parkingLotId && i.IsAvailable
                 && i.Price > 0
                 && (i.StockQuantity == null || i.StockQuantity > 0),
            cancellationToken);

    public Task<MenuOrder?> GetOrderAsync(Guid orderId,
        CancellationToken cancellationToken = default) =>
        db.MenuOrders
            .Include(o => o.Items).ThenInclude(i => i.Options)
            .Include(o => o.SplitParts)
            .Include(o => o.ParkingLot)
            .Include(o => o.User)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

    public async Task<IReadOnlyList<MenuOrder>> ListOrdersByLotAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default) =>
        await db.MenuOrders
            .Include(o => o.Items).ThenInclude(i => i.Options)
            .Include(o => o.SplitParts)
            .Include(o => o.User)
            .AsSplitQuery()
            .Where(o => o.ParkingLotId == parkingLotId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MenuOrder>> ListOrdersByUserAsync(
        Guid userId, int take, CancellationToken cancellationToken = default) =>
        await db.MenuOrders
            .Include(o => o.Items).ThenInclude(i => i.Options)
            .Include(o => o.SplitParts)
            .AsSplitQuery()
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountOpenOrdersAsync(Guid userId, Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        db.MenuOrders.CountAsync(
            o => o.UserId == userId && o.ParkingLotId == parkingLotId
                 && MenuOrder.OpenStatuses.Contains(o.Status),
            cancellationToken);

    public Task<int> CountOrdersSinceAsync(Guid userId, Guid parkingLotId,
        DateTime sinceUtc, CancellationToken cancellationToken = default) =>
        db.MenuOrders.CountAsync(
            o => o.UserId == userId && o.ParkingLotId == parkingLotId
                 && o.CreatedAtUtc >= sinceUtc, cancellationToken);

    public void AddOrder(MenuOrder order) => db.MenuOrders.Add(order);

    public void AddOrderItems(IEnumerable<MenuOrderItem> items) =>
        db.MenuOrderItems.AddRange(items);

    public void AddOrderItemOptions(IEnumerable<MenuOrderItemOption> options) =>
        db.MenuOrderItemOptions.AddRange(options);

    public void AddSplitParts(IEnumerable<MenuOrderSplitPart> parts) =>
        db.MenuOrderSplitParts.AddRange(parts);

    public void RemoveSplitParts(IEnumerable<MenuOrderSplitPart> parts) =>
        db.MenuOrderSplitParts.RemoveRange(parts);

    public async Task<bool> LockLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        // Mesmo lock das reservas (linha do local até o fim da
        // transação, nos dois providers).
        var isPostgres = db.Database.ProviderName?.Contains(
            "Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        var sql = isPostgres
            ? "SELECT \"Id\" AS \"Value\" FROM \"ParkingLots\" WHERE \"Id\" = {0} FOR UPDATE"
            : "SELECT [Id] AS [Value] FROM [ParkingLots] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}";
        var ids = await db.Database
            .SqlQueryRaw<Guid>(sql, parkingLotId)
            .ToListAsync(cancellationToken);
        return ids.Count > 0;
    }

    public async Task ReloadOrderAsync(MenuOrder order,
        CancellationToken cancellationToken = default)
    {
        await db.Entry(order).ReloadAsync(cancellationToken);
        // Partes da divisão também: pagamento de parte simultâneo não
        // pode ser sobrescrito pela cópia velha. Parte criada por
        // outra transação (divisão simultânea) entra na coleção;
        // parte removida por ela sai.
        var freshParts = await db.MenuOrderSplitParts
            .Where(part => part.MenuOrderId == order.Id)
            .ToListAsync(cancellationToken);
        foreach (var part in freshParts)
            await db.Entry(part).ReloadAsync(cancellationToken);
        var freshIds = freshParts.Select(part => part.Id).ToHashSet();
        foreach (var stale in order.SplitParts
                     .Where(part => !freshIds.Contains(part.Id)).ToList())
            order.SplitParts.Remove(stale);
        foreach (var part in freshParts)
            if (order.SplitParts.All(p => p.Id != part.Id))
                order.SplitParts.Add(part);
    }

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work,
        CancellationToken cancellationToken = default)
    {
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
