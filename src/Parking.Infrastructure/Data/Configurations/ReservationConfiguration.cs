using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Reservas de mesa/vaga. Status gravado como texto com os códigos da
/// API ("pending"/"confirmed"/...), mesmo padrão da aprovação de local.
/// FKs em cascata dos dois lados (excluir a conta apaga as reservas
/// dela; apagar o local apaga as reservas dele) — sem multiple cascade
/// paths porque conta → local é Restrict.
/// </summary>
public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservations");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.StartsAtUtc).IsRequired();
        builder.Property(r => r.EndsAtUtc).IsRequired();
        builder.Property(r => r.PartySize).IsRequired();
        builder.Property(r => r.Phone).HasMaxLength(Reservation.MaxPhoneLength);
        builder.Property(r => r.Note).HasMaxLength(Reservation.MaxNoteLength);
        builder.Property(r => r.Status).HasMaxLength(20).IsRequired();
        builder.Property(r => r.StatusReason)
            .HasMaxLength(Reservation.MaxStatusReasonLength);
        builder.Property(r => r.CreatedAtUtc).IsRequired();
        builder.Property(r => r.UpdatedAtUtc).IsRequired();
        builder.Property(r => r.DecidedAtUtc);

        // Capacidade e lista do dono: reservas do local por status e
        // início (sobreposição e pendentes aguardando decisão).
        builder.HasIndex(r => new { r.ParkingLotId, r.Status, r.StartsAtUtc });
        // Minhas reservas e exportação (conta visitante).
        builder.HasIndex(r => new { r.UserId, r.StartsAtUtc });
        // Pendentes da plataforma (summary da administração).
        builder.HasIndex(r => new { r.Status, r.StartsAtUtc });

        builder.HasOne(r => r.ParkingLot)
            .WithMany()
            .HasForeignKey(r => r.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
