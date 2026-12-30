using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class MenuRepository(ParkingDbContext db) : IMenuRepository
{
    public async Task<IReadOnlyList<MenuCategory>> ListCategoriesAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        await db.MenuCategories
            .Include(c => c.Items.OrderBy(item => item.SortOrder))
                .ThenInclude(item => item.OptionGroups
                    .OrderBy(group => group.SortOrder))
                    .ThenInclude(group => group.Options
                        .OrderBy(option => option.SortOrder))
            .Where(c => c.ParkingLotId == parkingLotId)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> ItemCountsByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, CancellationToken cancellationToken = default)
    {
        if (parkingLotIds.Count == 0)
            return new Dictionary<Guid, int>();

        // Uma consulta agrupada para todos os lotes (sem N+1 nos cards).
        var rows = await db.MenuItems
            .AsNoTracking()
            .Where(i => parkingLotIds.Contains(i.ParkingLotId))
            .GroupBy(i => i.ParkingLotId)
            .Select(g => new { ParkingLotId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ParkingLotId, r => r.Count);
    }

    public void AddCategory(MenuCategory category) =>
        db.MenuCategories.Add(category);

    public void AddItem(MenuItem item) =>
        db.MenuItems.Add(item);

    public void RemoveCategory(MenuCategory category) =>
        db.MenuCategories.Remove(category);

    public void RemoveItem(MenuItem item) =>
        db.MenuItems.Remove(item);

    public void AddOptionGroup(MenuItemOptionGroup group) =>
        db.MenuItemOptionGroups.Add(group);

    public void RemoveOptionGroup(MenuItemOptionGroup group) =>
        db.MenuItemOptionGroups.Remove(group);

    public void AddOption(MenuItemOption option) =>
        db.MenuItemOptions.Add(option);

    public void RemoveOption(MenuItemOption option) =>
        db.MenuItemOptions.Remove(option);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
