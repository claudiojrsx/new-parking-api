using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToTable("Reviews");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Rating).IsRequired();
        builder.Property(r => r.AuthorName).HasMaxLength(40).IsRequired();
        builder.Property(r => r.Comment).HasMaxLength(500);
        // Só o hash SHA-256 (hex, 64 caracteres) do token do aparelho.
        builder.Property(r => r.ReviewerTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(r => r.IsHidden).IsRequired();
        builder.Property(r => r.OwnerResponse).HasMaxLength(500);
        builder.Property(r => r.CreatedAtUtc).IsRequired();
        builder.Property(r => r.UpdatedAtUtc).IsRequired();

        // Uma avaliação por aparelho por estacionamento.
        builder.HasIndex(r => new { r.ParkingLotId, r.ReviewerTokenHash }).IsUnique();
        // Lista pública (mais recentes primeiro) e agregados de média.
        builder.HasIndex(r => new { r.ParkingLotId, r.IsHidden, r.CreatedAtUtc });
        // Uma avaliação por conta por local — só para quem avaliou logado
        // ou vinculou depois: o filtro deixa as anônimas (UserId null)
        // fora do índice. Sintaxe do SQL Server aqui; o ParkingDbContext
        // reescreve com aspas no PostgreSQL (mesmo padrão das vagas).
        builder.HasIndex(r => new { r.ParkingLotId, r.UserId }).IsUnique()
            .HasFilter("[UserId] IS NOT NULL");
        // Avaliações da conta (GET /me/reviews, exportação, exclusão).
        builder.HasIndex(r => r.UserId);

        builder.HasOne(r => r.ParkingLot)
            .WithMany()
            .HasForeignKey(r => r.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
        // Conta excluída desvincula a avaliação (a Application anonimiza
        // nome e hash do aparelho antes; o SET NULL é a rede de segurança
        // do banco). Sem multiple cascade paths: conta -> local é
        // Restrict, então o caminho da conta até aqui é só este.
        builder.HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
