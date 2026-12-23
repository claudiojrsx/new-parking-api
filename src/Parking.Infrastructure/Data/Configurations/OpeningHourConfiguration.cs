using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class OpeningHourConfiguration : IEntityTypeConfiguration<OpeningHour>
{
    public void Configure(EntityTypeBuilder<OpeningHour> builder)
    {
        builder.ToTable("OpeningHours");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.DayOfWeek).IsRequired();
        // TimeOnly vira `time` no SQL Server.
        builder.Property(h => h.OpensAt);
        builder.Property(h => h.ClosesAt);
        builder.Property(h => h.IsClosed).IsRequired();
        builder.Property(h => h.Is24Hours).IsRequired();

        // Um registro por dia da semana para cada estacionamento.
        builder.HasIndex(h => new { h.ParkingLotId, h.DayOfWeek }).IsUnique();

        builder.HasOne(h => h.ParkingLot)
            .WithMany(p => p.WeeklyHours)
            .HasForeignKey(h => h.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
