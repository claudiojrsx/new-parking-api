using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class AvailabilityConfiguration : IEntityTypeConfiguration<Availability>
{
    public void Configure(EntityTypeBuilder<Availability> builder)
    {
        builder.ToTable("Availabilities", table =>
            table.HasCheckConstraint("CK_Availabilities_Range",
                "[AvailableSpots] >= 0 AND [AvailableSpots] <= [TotalSpots]"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.TotalSpots).IsRequired();
        builder.Property(a => a.AvailableSpots).IsRequired();
        builder.Property(a => a.UpdatedAt).IsRequired();
        builder.HasIndex(a => a.ParkingLotId).IsUnique();
    }
}
