using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;
using Parking.Infrastructure.Data;

namespace Parking.Infrastructure.Repositories;

public class ClientPaymentRepository(ParkingDbContext db) : IClientPaymentRepository
{
    public async Task<IReadOnlyList<ClientPayment>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.ClientPayments.AsNoTracking().Include(p => p.User)
            .OrderByDescending(p => p.DueAtUtc).ThenByDescending(p => p.CreatedAtUtc)
            .Take(500).ToListAsync(cancellationToken);
    public Task<ClientPayment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ClientPayments.Include(p => p.User).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    public void Add(ClientPayment payment) => db.ClientPayments.Add(payment);
    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);
}
