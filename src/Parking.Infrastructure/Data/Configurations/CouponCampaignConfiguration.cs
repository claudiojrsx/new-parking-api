using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class CouponCampaignConfiguration : IEntityTypeConfiguration<CouponCampaign>
{
    public void Configure(EntityTypeBuilder<CouponCampaign> builder)
    {
        builder.ToTable("CouponCampaigns");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Title).HasMaxLength(CouponCampaign.MaxTitleLength).IsRequired();
        builder.Property(c => c.Description).HasMaxLength(CouponCampaign.MaxDescriptionLength);
        builder.Property(c => c.StartsAtUtc);
        builder.Property(c => c.EndsAtUtc).IsRequired();
        builder.Property(c => c.UsageLimit);
        builder.Property(c => c.IsActive).IsRequired();
        // Custo em pontos: null = campanha normal; preenchido =
        // recompensa de fidelidade (só logado com saldo pega).
        builder.Property(c => c.PointsCost);
        builder.Property(c => c.CreatedAtUtc).IsRequired();
        builder.Property(c => c.UpdatedAtUtc).IsRequired();

        // Campanhas de um local (dono e público filtram por local + janela).
        builder.HasIndex(c => new { c.ParkingLotId, c.IsActive, c.EndsAtUtc });
        // Recompensas pegáveis (GET /me/points filtra por custo + janela).
        builder.HasIndex(c => new { c.PointsCost, c.IsActive, c.EndsAtUtc });

        builder.HasOne(c => c.ParkingLot)
            .WithMany()
            .HasForeignKey(c => c.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
