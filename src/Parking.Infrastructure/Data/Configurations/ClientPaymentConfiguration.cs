using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class ClientPaymentConfiguration : IEntityTypeConfiguration<ClientPayment>
{
    public void Configure(EntityTypeBuilder<ClientPayment> builder)
    {
        builder.ToTable("ClientPayments");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Plan).HasConversion(
            plan => plan == AccountPlan.Plus ? "plus" : plan == AccountPlan.Pro ? "pro" : plan == AccountPlan.Multi ? "multi" : "essential",
            code => code == "plus" ? AccountPlan.Plus : code == "pro" ? AccountPlan.Pro : code == "multi" ? AccountPlan.Multi : AccountPlan.Essential)
            .HasMaxLength(20).IsRequired();
        builder.Property(p => p.Amount).HasPrecision(12, 2).IsRequired();
        builder.Property(p => p.Method).HasMaxLength(30).IsRequired();
        builder.Property(p => p.Status).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Reference).HasMaxLength(160);
        builder.Property(p => p.Notes).HasMaxLength(500);
        builder.HasIndex(p => new { p.UserId, p.DueAtUtc });
        builder.HasIndex(p => new { p.Status, p.DueAtUtc });
        builder.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
