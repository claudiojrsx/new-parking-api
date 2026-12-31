using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Itens (serviços) de um agendamento de estúdio: um snapshot por
/// serviço escolhido, na ordem. Apagar a reserva apaga os itens
/// (cascade); excluir o serviço desvincula o item (SET NULL no
/// PostgreSQL; Restrict + desvinculo explícito no SQL Server, mesmo
/// desenho de Reservations.ServiceId — ver ParkingDbContext).
/// </summary>
public class ReservationServiceItemConfiguration
    : IEntityTypeConfiguration<ReservationServiceItem>
{
    public void Configure(EntityTypeBuilder<ReservationServiceItem> builder)
    {
        builder.ToTable("ReservationServices");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ServiceName)
            .HasMaxLength(MenuItem.MaxNameLength).IsRequired();
        builder.Property(item => item.DurationMinutes).IsRequired();
        builder.Property(item => item.Price).HasPrecision(10, 2).IsRequired();
        builder.Property(item => item.SortOrder).IsRequired();

        builder.HasIndex(item => new { item.ReservationId, item.SortOrder });
        builder.HasIndex(item => item.MenuItemId);

        builder.HasOne(item => item.Reservation)
            .WithMany(reservation => reservation.Services)
            .HasForeignKey(item => item.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.MenuItem)
            .WithMany()
            .HasForeignKey(item => item.MenuItemId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
