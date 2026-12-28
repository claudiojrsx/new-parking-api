using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class MenuCategoryConfiguration : IEntityTypeConfiguration<MenuCategory>
{
    public void Configure(EntityTypeBuilder<MenuCategory> builder)
    {
        builder.ToTable("MenuCategories");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Name).HasMaxLength(MenuCategory.MaxNameLength).IsRequired();
        builder.Property(c => c.SortOrder).IsRequired();
        builder.Property(c => c.CreatedAtUtc).IsRequired();
        builder.Property(c => c.UpdatedAtUtc).IsRequired();

        // Cardápio ordenado de um local.
        builder.HasIndex(c => new { c.ParkingLotId, c.SortOrder });

        builder.HasOne(c => c.ParkingLot)
            .WithMany(lot => lot.MenuCategories)
            .HasForeignKey(c => c.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
