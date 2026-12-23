using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class PriceTableConfiguration : IEntityTypeConfiguration<PriceTable>
{
    public void Configure(EntityTypeBuilder<PriceTable> builder)
    {
        builder.ToTable("PriceTables");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.FirstHour).HasPrecision(10, 2).IsRequired();
        builder.Property(t => t.AdditionalHour).HasPrecision(10, 2).IsRequired();
        builder.Property(t => t.DailyRate).HasPrecision(10, 2);
        builder.Property(t => t.MonthlyRate).HasPrecision(10, 2);
        builder.HasIndex(t => t.ParkingLotId).IsUnique();
    }
}
