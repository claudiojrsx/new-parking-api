using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Avisos da central de alertas. FK da conta em cascata (excluir a conta
/// apaga os avisos) e FK do local também em cascata (local apagado de
/// verdade leva os avisos dele — sem multiple cascade paths porque o
/// dono do local é Restrict, como nos favoritos). O índice único
/// filtrado (UserId, DedupeKey) é a garantia de dedupe no banco; o
/// filtro aqui é o do SQL Server e o ParkingDbContext troca pela
/// sintaxe do Postgres, mesmo desenho de CouponClaims/Reviews.
/// </summary>
public class UserNotificationConfiguration : IEntityTypeConfiguration<UserNotification>
{
    public void Configure(EntityTypeBuilder<UserNotification> builder)
    {
        builder.ToTable("UserNotifications");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Type)
            .HasMaxLength(UserNotification.MaxTypeLength).IsRequired();
        builder.Property(n => n.Category)
            .HasMaxLength(UserNotification.MaxCategoryLength).IsRequired();
        builder.Property(n => n.Title)
            .HasMaxLength(UserNotification.MaxTitleLength).IsRequired();
        builder.Property(n => n.Body)
            .HasMaxLength(UserNotification.MaxBodyLength).IsRequired();
        builder.Property(n => n.LinkUrl)
            .HasMaxLength(UserNotification.MaxLinkUrlLength).IsRequired();
        builder.Property(n => n.DedupeKey)
            .HasMaxLength(UserNotification.MaxDedupeKeyLength);
        builder.Property(n => n.CreatedAtUtc).IsRequired();
        builder.Property(n => n.ReadAtUtc);

        // Lista da central (recentes primeiro) e contador de não lidos.
        builder.HasIndex(n => new { n.UserId, n.CreatedAtUtc });
        builder.HasIndex(n => new { n.UserId, n.ReadAtUtc });
        // Dedupe: um aviso por conta por chave (null não entra).
        builder.HasIndex(n => new { n.UserId, n.DedupeKey }).IsUnique()
            .HasFilter("[DedupeKey] IS NOT NULL");
        // Anti-spam de movimento (tipo+local na janela) e cascata do local.
        builder.HasIndex(n => new { n.UserId, n.Type, n.PlaceId, n.CreatedAtUtc });
        builder.HasIndex(n => n.PlaceId);

        builder.HasOne(n => n.User)
            .WithMany()
            .HasForeignKey(n => n.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(n => n.Place)
            .WithMany()
            .HasForeignKey(n => n.PlaceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
