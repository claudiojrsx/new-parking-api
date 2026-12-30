using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Profissionais do estúdio de beleza (agenda de verdade). FK do local
/// em cascata: apagar o local de vez apaga a equipe dele (a exclusão
/// comum do dono é lógica). PhotoUrl existe sem upload nesta etapa.
/// </summary>
public class StudioProfessionalConfiguration
    : IEntityTypeConfiguration<StudioProfessional>
{
    public void Configure(EntityTypeBuilder<StudioProfessional> builder)
    {
        builder.ToTable("StudioProfessionals");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name)
            .HasMaxLength(StudioProfessional.MaxNameLength).IsRequired();
        builder.Property(p => p.PhotoUrl).HasMaxLength(500);
        builder.Property(p => p.IsActive).IsRequired();
        builder.Property(p => p.SortOrder).IsRequired();
        builder.Property(p => p.CreatedAtUtc).IsRequired();
        builder.Property(p => p.UpdatedAtUtc).IsRequired();

        // Equipe do estúdio na ordem de exibição/desempate.
        builder.HasIndex(p => new { p.ParkingLotId, p.SortOrder });

        builder.HasOne(p => p.ParkingLot)
            .WithMany()
            .HasForeignKey(p => p.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// Join profissional ↔ serviço que atende (sem linhas = atende
/// todos). FK do profissional em cascata; FK do serviço Restrict de
/// propósito: local → profissional → join e local → categoria →
/// serviço → join seriam multiple cascade paths, que o SQL Server
/// recusa — excluir item/categoria limpa os joins antes, na
/// Application (MenuService).
/// </summary>
public class StudioProfessionalServiceConfiguration
    : IEntityTypeConfiguration<StudioProfessionalService>
{
    public void Configure(EntityTypeBuilder<StudioProfessionalService> builder)
    {
        builder.ToTable("StudioProfessionalServices");
        builder.HasKey(s => new { s.ProfessionalId, s.MenuItemId });

        // Quem atende um serviço (e limpeza ao excluir o serviço).
        builder.HasIndex(s => s.MenuItemId);

        builder.HasOne(s => s.Professional)
            .WithMany(p => p.Services)
            .HasForeignKey(s => s.ProfessionalId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(s => s.MenuItem)
            .WithMany()
            .HasForeignKey(s => s.MenuItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// Jornada semanal do profissional (0 ou 7 registros, um por dia) —
/// mesmo desenho de OpeningHours. FK em cascata do profissional.
/// </summary>
public class StudioProfessionalWorkingHourConfiguration
    : IEntityTypeConfiguration<StudioProfessionalWorkingHour>
{
    public void Configure(
        EntityTypeBuilder<StudioProfessionalWorkingHour> builder)
    {
        builder.ToTable("StudioProfessionalWorkingHours");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.DayOfWeek).IsRequired();
        // TimeOnly vira `time` nos dois providers.
        builder.Property(h => h.OpensAt);
        builder.Property(h => h.ClosesAt);
        builder.Property(h => h.IsClosed).IsRequired();
        builder.Property(h => h.Is24Hours).IsRequired();

        // Um registro por dia da semana para cada profissional.
        builder.HasIndex(h => new { h.ProfessionalId, h.DayOfWeek }).IsUnique();

        builder.HasOne(h => h.Professional)
            .WithMany(p => p.WorkingHours)
            .HasForeignKey(h => h.ProfessionalId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// Bloqueios de agenda do estúdio (professionalId null = local todo).
/// FK do local em cascata; FK do profissional Restrict de propósito
/// (local → bloqueio e local → profissional → bloqueio seriam
/// multiple cascade paths no SQL Server) — excluir o profissional
/// apaga os bloqueios só dele antes, na Application. SetNull também
/// não serve: viraria bloqueio do local inteiro sem ninguém pedir.
/// </summary>
public class StudioTimeBlockConfiguration
    : IEntityTypeConfiguration<StudioTimeBlock>
{
    public void Configure(EntityTypeBuilder<StudioTimeBlock> builder)
    {
        builder.ToTable("StudioTimeBlocks");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.StartsAtUtc).IsRequired();
        builder.Property(b => b.EndsAtUtc).IsRequired();
        builder.Property(b => b.Reason)
            .HasMaxLength(StudioTimeBlock.MaxReasonLength);
        builder.Property(b => b.CreatedAtUtc).IsRequired();

        // Bloqueios do local por início (grade e lista do dono).
        builder.HasIndex(b => new { b.ParkingLotId, b.StartsAtUtc });
        builder.HasIndex(b => b.ProfessionalId);

        builder.HasOne(b => b.ParkingLot)
            .WithMany()
            .HasForeignKey(b => b.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(b => b.Professional)
            .WithMany()
            .HasForeignKey(b => b.ProfessionalId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
