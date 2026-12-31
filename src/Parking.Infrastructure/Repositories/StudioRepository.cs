using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class StudioRepository(ParkingDbContext db) : IStudioRepository
{
    public async Task<IReadOnlyList<StudioProfessional>> ListProfessionalsAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default) =>
        await db.StudioProfessionals
            .Include(p => p.Services)
            .Include(p => p.WorkingHours)
            .Where(p => p.ParkingLotId == parkingLotId)
            .OrderBy(p => p.SortOrder)
            .ToListAsync(cancellationToken);

    public Task<StudioProfessional?> GetProfessionalAsync(Guid professionalId,
        CancellationToken cancellationToken = default) =>
        db.StudioProfessionals
            .Include(p => p.Services)
            .Include(p => p.WorkingHours)
            .FirstOrDefaultAsync(p => p.Id == professionalId, cancellationToken);

    public void AddProfessional(StudioProfessional professional) =>
        db.StudioProfessionals.Add(professional);

    public void RemoveProfessional(StudioProfessional professional) =>
        db.StudioProfessionals.Remove(professional);

    public void AddProfessionalService(StudioProfessionalService link) =>
        db.StudioProfessionalServices.Add(link);

    public void RemoveProfessionalService(StudioProfessionalService link) =>
        db.StudioProfessionalServices.Remove(link);

    public void AddWorkingHour(StudioProfessionalWorkingHour hour) =>
        db.StudioProfessionalWorkingHours.Add(hour);

    public void RemoveWorkingHour(StudioProfessionalWorkingHour hour) =>
        db.StudioProfessionalWorkingHours.Remove(hour);

    public async Task<IReadOnlyList<StudioTimeBlock>> ListBlocksAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default) =>
        await db.StudioTimeBlocks
            .Include(b => b.Professional)
            .Where(b => b.ParkingLotId == parkingLotId)
            .OrderBy(b => b.StartsAtUtc)
            .ToListAsync(cancellationToken);

    public Task<StudioTimeBlock?> GetBlockAsync(Guid blockId,
        CancellationToken cancellationToken = default) =>
        db.StudioTimeBlocks
            .Include(b => b.Professional)
            .FirstOrDefaultAsync(b => b.Id == blockId, cancellationToken);

    public void AddBlock(StudioTimeBlock block) => db.StudioTimeBlocks.Add(block);

    public void RemoveBlock(StudioTimeBlock block) =>
        db.StudioTimeBlocks.Remove(block);

    public async Task RemoveServiceLinksAsync(
        IReadOnlyCollection<Guid> menuItemIds,
        CancellationToken cancellationToken = default)
    {
        if (menuItemIds.Count == 0)
            return;
        await db.StudioProfessionalServices
            .Where(s => menuItemIds.Contains(s.MenuItemId))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task DetachReservationsFromServicesAsync(
        IReadOnlyCollection<Guid> menuItemIds,
        CancellationToken cancellationToken = default)
    {
        if (menuItemIds.Count == 0)
            return;
        // ExecuteUpdate direto no banco: agendamento rastreado no
        // contexto (se houver) não é o caminho desta limpeza — ela
        // roda antes de excluir o serviço, sem reserva carregada.
        await db.Reservations
            .Where(r => r.ServiceId != null
                        && menuItemIds.Contains(r.ServiceId.Value))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(r => r.ServiceId, (Guid?)null),
                cancellationToken);
        // Itens do agendamento (vários serviços): mesmo desvinculo,
        // snapshot de cada serviço fica.
        await db.ReservationServices
            .Where(item => item.MenuItemId != null
                           && menuItemIds.Contains(item.MenuItemId.Value))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    item => item.MenuItemId, (Guid?)null),
                cancellationToken);
    }

    public async Task DetachReservationsFromProfessionalAsync(
        Guid professionalId, CancellationToken cancellationToken = default) =>
        await db.Reservations
            .Where(r => r.ProfessionalId == professionalId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    r => r.ProfessionalId, (Guid?)null),
                cancellationToken);

    public async Task RemoveBlocksOfProfessionalAsync(Guid professionalId,
        CancellationToken cancellationToken = default) =>
        await db.StudioTimeBlocks
            .Where(b => b.ProfessionalId == professionalId)
            .ExecuteDeleteAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
