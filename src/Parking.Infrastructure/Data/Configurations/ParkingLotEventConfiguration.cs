using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class ParkingLotEventConfiguration : IEntityTypeConfiguration<ParkingLotEvent>
{
    public void Configure(EntityTypeBuilder<ParkingLotEvent> builder)
    {
        builder.ToTable("ParkingLotEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Type).IsRequired();
        builder.Property(e => e.OccurredAtUtc).IsRequired();

        // Consultas do painel: eventos de um lote (ou dos lotes do dono)
        // num intervalo, agrupados por tipo e dia.
        builder.HasIndex(e => new { e.ParkingLotId, e.OccurredAtUtc });
        builder.HasIndex(e => new { e.ParkingLotId, e.Type, e.OccurredAtUtc });

        builder.HasOne(e => e.ParkingLot)
            .WithMany()
            .HasForeignKey(e => e.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
