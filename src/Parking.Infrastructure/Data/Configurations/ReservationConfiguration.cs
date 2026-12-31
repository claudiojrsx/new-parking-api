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
        // Agendamento de estúdio: FKs opcionais + snapshots (nome/
        // duração/preço/profissional no ato). Reserva genérica: tudo
        // null. Preço snapshot decimal(10,2), como o do serviço.
        // ServiceName é o resumo (nomes unidos com " + " quando há
        // vários serviços): coluna maior que o nome de um serviço só.
        builder.Property(r => r.ServiceName)
            .HasMaxLength(Reservation.MaxServiceNameSnapshotLength);
        builder.Property(r => r.ServiceDurationMinutes);
        builder.Property(r => r.ServicePrice).HasPrecision(10, 2);
        builder.Property(r => r.ProfessionalName)
            .HasMaxLength(StudioProfessional.MaxNameLength);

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
        // Excluir serviço/profissional desvincula o agendamento
        // (SET NULL) e o snapshot preserva o histórico. No SQL Server
        // o ParkingDbContext troca as duas FKs para Restrict: local →
        // reserva (cascade) + local → categoria → serviço → reserva
        // (set null) seriam multiple cascade paths e ele recusaria a
        // migration; lá quem desvincula é a Application, antes de
        // excluir (MenuService/StudioBookingService).
        builder.HasOne(r => r.Service)
            .WithMany()
            .HasForeignKey(r => r.ServiceId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(r => r.Professional)
            .WithMany()
            .HasForeignKey(r => r.ProfessionalId)
            .OnDelete(DeleteBehavior.SetNull);
        // Ocupação da grade por profissional e desvinculo na exclusão.
        builder.HasIndex(r => new { r.ProfessionalId, r.StartsAtUtc });
        builder.HasIndex(r => r.ServiceId);
    }
}
