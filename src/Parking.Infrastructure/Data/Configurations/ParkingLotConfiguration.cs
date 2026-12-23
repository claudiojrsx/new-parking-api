using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class ParkingLotConfiguration : IEntityTypeConfiguration<ParkingLot>
{
    public void Configure(EntityTypeBuilder<ParkingLot> builder)
    {
        builder.ToTable("ParkingLots");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).HasMaxLength(120).IsRequired();
        builder.Property(p => p.Address).HasMaxLength(250).IsRequired();
        builder.Property(p => p.Neighborhood).HasMaxLength(80);
        builder.Property(p => p.Latitude).IsRequired();
        builder.Property(p => p.Longitude).IsRequired();
        builder.Property(p => p.Phone).HasMaxLength(20);
        builder.Property(p => p.WhatsApp).HasMaxLength(20);
        builder.Property(p => p.OpeningHours).HasMaxLength(120);
        builder.Property(p => p.PhotoUrl).HasMaxLength(500);
        // Flags gravadas como int; registros antigos nascem sem comodidades.
        builder.Property(p => p.Amenities).HasConversion<int>()
            .HasDefaultValue(Amenities.None).IsRequired();
        builder.Property(p => p.IsActive).IsRequired();
        builder.Property(p => p.CreatedAt).IsRequired();
        builder.Property(p => p.UpdatedAt).IsRequired();

        builder.HasIndex(p => p.OwnerId);
        // Índice para a busca por proximidade da semana 2.
        builder.HasIndex(p => new { p.Latitude, p.Longitude });

        builder.HasOne(p => p.Owner)
            .WithMany(u => u.ParkingLots)
            .HasForeignKey(p => p.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.PriceTable)
            .WithOne(t => t.ParkingLot)
            .HasForeignKey<PriceTable>(t => t.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(p => p.Availability)
            .WithOne(a => a.ParkingLot)
            .HasForeignKey<Availability>(a => a.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
