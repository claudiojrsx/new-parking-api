using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class CouponClaimConfiguration : IEntityTypeConfiguration<CouponClaim>
{
    public void Configure(EntityTypeBuilder<CouponClaim> builder)
    {
        builder.ToTable("CouponClaims");
        builder.HasKey(c => c.Id);
        // Código legível MARE-XXXX-XXXX, único no banco inteiro.
        builder.Property(c => c.Code).HasMaxLength(CouponClaim.CodeLength).IsRequired();
        // Só o hash SHA-256 (hex, 64 caracteres) do token do aparelho.
        builder.Property(c => c.DeviceTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(c => c.ClaimedAtUtc).IsRequired();
        builder.Property(c => c.RedeemedAtUtc);

        builder.HasIndex(c => c.Code).IsUnique();
        // Um cupom por aparelho por campanha.
        builder.HasIndex(c => new { c.CampaignId, c.DeviceTokenHash }).IsUnique();
        // Contadores da campanha (pegos/resgatados) e cupons do local.
        builder.HasIndex(c => new { c.CampaignId, c.RedeemedAtUtc });
        builder.HasIndex(c => c.ParkingLotId);
        // Um cupom por conta por campanha — só para quem pegou logado ou
        // vinculou depois: o filtro deixa os anônimos (UserId null) fora
        // do índice, então vários cupons só-do-aparelho coexistem. A
        // sintaxe do filtro aqui é a do SQL Server; no PostgreSQL o
        // ParkingDbContext reescreve com aspas (mesmo padrão da check
        // constraint de vagas).
        builder.HasIndex(c => new { c.CampaignId, c.UserId }).IsUnique()
            .HasFilter("[UserId] IS NOT NULL");
        // Cupons da conta (GET /me/coupons, exportação, exclusão).
        builder.HasIndex(c => c.UserId);

        // Excluir a campanha exclui os cupons pegos dela.
        builder.HasOne(c => c.Campaign)
            .WithMany()
            .HasForeignKey(c => c.CampaignId)
            .OnDelete(DeleteBehavior.Cascade);
        // ParkingLotId é denormalizado e a FK é Restrict de propósito:
        // local -> campanha (cascade) -> claim (cascade) já é um caminho;
        // local -> claim em cascade seria multiple cascade paths e o SQL
        // Server recusaria a migration. O local é excluído logicamente
        // (IsActive), então na prática nada fica órfão.
        builder.HasOne(c => c.ParkingLot)
            .WithMany()
            .HasForeignKey(c => c.ParkingLotId)
            .OnDelete(DeleteBehavior.Restrict);
        // Conta excluída desvincula o cupom (UserId vira null): o código
        // já emitido continua validável, anônimo. A Application também
        // desvincula explicitamente na exclusão; o SET NULL é a rede de
        // segurança do banco. Sem multiple cascade paths: até o claim, o
        // caminho da conta é só este (conta -> local é Restrict).
        builder.HasOne(c => c.User)
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
