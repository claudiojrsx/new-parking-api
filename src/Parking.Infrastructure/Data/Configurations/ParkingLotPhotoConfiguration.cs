using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class ParkingLotPhotoConfiguration : IEntityTypeConfiguration<ParkingLotPhoto>
{
    public void Configure(EntityTypeBuilder<ParkingLotPhoto> builder)
    {
        builder.ToTable("ParkingLotPhotos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Url).HasMaxLength(500).IsRequired();
        builder.Property(p => p.SortOrder).IsRequired();
        builder.Property(p => p.CreatedAtUtc).IsRequired();

        // Galeria ordenada de um lote (a primeira é a capa).
        builder.HasIndex(p => new { p.ParkingLotId, p.SortOrder });

        builder.HasOne(p => p.ParkingLot)
            .WithMany(lot => lot.Photos)
            .HasForeignKey(p => p.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
