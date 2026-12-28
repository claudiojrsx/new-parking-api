using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Assinaturas de Web Push por conta/aparelho. Endpoint único pelo hash
/// SHA-256 (endpoint completo pode passar do teto de chave de índice do
/// SQL Server): um endpoint pertence a uma conta só, e registrar de
/// outra conta transfere a linha. FK da conta em cascata — excluir a
/// conta (própria ou pela administração, mesmo núcleo) apaga as
/// assinaturas junto, sem caminho extra de exclusão.
/// </summary>
public class PushSubscriptionConfiguration
    : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> builder)
    {
        builder.ToTable("PushSubscriptions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Endpoint)
            .HasMaxLength(PushSubscription.MaxEndpointLength).IsRequired();
        builder.Property(s => s.EndpointHash)
            .HasMaxLength(PushSubscription.EndpointHashLength).IsRequired();
        builder.Property(s => s.P256dh)
            .HasMaxLength(PushSubscription.MaxP256dhLength).IsRequired();
        builder.Property(s => s.Auth)
            .HasMaxLength(PushSubscription.MaxAuthLength).IsRequired();
        builder.Property(s => s.UserAgent)
            .HasMaxLength(PushSubscription.MaxUserAgentLength);
        builder.Property(s => s.CreatedAtUtc).IsRequired();
        builder.Property(s => s.LastUsedAtUtc).IsRequired();

        // Um endpoint = uma assinatura (upsert/troca de dono por aqui).
        builder.HasIndex(s => s.EndpointHash).IsUnique();
        // Assinaturas da conta (envio, exportação, teto por conta).
        builder.HasIndex(s => new { s.UserId, s.LastUsedAtUtc });

        builder.HasOne(s => s.User)
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
