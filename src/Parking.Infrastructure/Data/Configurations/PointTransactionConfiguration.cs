using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Livro-razão de pontos de fidelidade. FK da conta em cascata (excluir
/// a conta apaga os lançamentos) e FK do claim com SET NULL (excluir a
/// campanha/claim não apaga o histórico; o lançamento fica sem claim).
/// PlaceId/CampaignId são denormalizados sem FK de propósito — o
/// histórico sobrevive à exclusão do local/campanha, com o nome do
/// local congelado em PlaceName (ver PointTransaction).
///
/// O dedupe mora no banco: índice único filtrado por tipo sobre
/// CouponClaimId — um earn por claim (revalidar/corrida nunca credita
/// duas vezes) e um spend por claim (um débito por recompensa pega).
/// Os filtros aqui são os do SQL Server; no PostgreSQL o
/// ParkingDbContext reescreve com aspas, mesmo desenho de
/// CouponClaims/UserNotifications. Sem multiple cascade paths: até o
/// lançamento, o caminho em cascata da conta é só o direto
/// (conta -> local é Restrict e claim -> lançamento é SET NULL).
/// </summary>
public class PointTransactionConfiguration
    : IEntityTypeConfiguration<PointTransaction>
{
    public void Configure(EntityTypeBuilder<PointTransaction> builder)
    {
        builder.ToTable("PointTransactions");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Type)
            .HasMaxLength(PointTransaction.MaxTypeLength).IsRequired();
        builder.Property(t => t.Points).IsRequired();
        builder.Property(t => t.Description)
            .HasMaxLength(PointTransaction.MaxDescriptionLength).IsRequired();
        builder.Property(t => t.PlaceName)
            .HasMaxLength(PointTransaction.MaxPlaceNameLength);
        builder.Property(t => t.CreatedAtUtc).IsRequired();

        // Histórico da conta (recentes primeiro) e exportação.
        builder.HasIndex(t => new { t.UserId, t.CreatedAtUtc });
        // Dedupe do ganho: um earn por claim.
        builder.HasIndex(t => t.CouponClaimId, "UX_PointTransactions_EarnClaim")
            .IsUnique()
            .HasFilter("[CouponClaimId] IS NOT NULL AND [Type] = 'earn'");
        // Dedupe da troca: um spend por claim.
        builder.HasIndex(t => t.CouponClaimId, "UX_PointTransactions_SpendClaim")
            .IsUnique()
            .HasFilter("[CouponClaimId] IS NOT NULL AND [Type] = 'spend'");
        // Pontos emitidos por campanha (área do dono).
        builder.HasIndex(t => new { t.CampaignId, t.Type });
        // Dedupe do ganho da comanda: um earn por pedido entregue
        // (MenuOrderId denormalizado sem FK; filtro do PostgreSQL é
        // reescrito com aspas no ParkingDbContext).
        builder.HasIndex(t => t.MenuOrderId, "UX_PointTransactions_EarnMenuOrder")
            .IsUnique()
            .HasFilter("[MenuOrderId] IS NOT NULL AND [Type] = 'earn'");

        builder.HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(t => t.CouponClaim)
            .WithMany()
            .HasForeignKey(t => t.CouponClaimId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
