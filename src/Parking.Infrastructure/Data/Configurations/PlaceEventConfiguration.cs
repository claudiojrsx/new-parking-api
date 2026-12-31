using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class PlaceEventConfiguration : IEntityTypeConfiguration<PlaceEvent>
{
    // Categoria e recorrência gravadas como texto com o mesmo código da
    // API ("liveMusic"/"happyHour"/..., "none"/"weekly"), como o tipo da
    // câmera: o banco fica legível numa consulta manual. Valor
    // desconhecido no banco (edição manual) cai em "other"/"none" em vez
    // de quebrar a leitura.
    private static readonly ValueConverter<PlaceEventCategory, string> CategoryConverter = new(
        category => category == PlaceEventCategory.LiveMusic ? "liveMusic"
            : category == PlaceEventCategory.HappyHour ? "happyHour"
            : category == PlaceEventCategory.Feijoada ? "feijoada"
            : category == PlaceEventCategory.SportsTv ? "sportsTv"
            : category == PlaceEventCategory.Party ? "party"
            : category == PlaceEventCategory.Promotion ? "promotion"
            : "other",
        code => code == "liveMusic" ? PlaceEventCategory.LiveMusic
            : code == "happyHour" ? PlaceEventCategory.HappyHour
            : code == "feijoada" ? PlaceEventCategory.Feijoada
            : code == "sportsTv" ? PlaceEventCategory.SportsTv
            : code == "party" ? PlaceEventCategory.Party
            : code == "promotion" ? PlaceEventCategory.Promotion
            : PlaceEventCategory.Other);

    private static readonly ValueConverter<PlaceEventRecurrence, string> RecurrenceConverter = new(
        recurrence => recurrence == PlaceEventRecurrence.Weekly ? "weekly" : "none",
        code => code == "weekly"
            ? PlaceEventRecurrence.Weekly
            : PlaceEventRecurrence.None);

    public void Configure(EntityTypeBuilder<PlaceEvent> builder)
    {
        builder.ToTable("PlaceEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Title).HasMaxLength(PlaceEvent.MaxTitleLength).IsRequired();
        builder.Property(e => e.Category).HasConversion(CategoryConverter)
            .HasMaxLength(20).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(PlaceEvent.MaxDescriptionLength);
        builder.Property(e => e.Recurrence).HasConversion(RecurrenceConverter)
            .HasMaxLength(20).IsRequired();
        // DateOnly vira `date` nos dois providers; TimeOnly vira `time`.
        builder.Property(e => e.EventDate);
        // DayOfWeek gravado como int (0 = domingo … 6 = sábado), como o
        // horário de funcionamento.
        builder.Property(e => e.Weekday);
        builder.Property(e => e.StartTime).IsRequired();
        builder.Property(e => e.EndTime).IsRequired();
        builder.Property(e => e.IsActive).IsRequired();
        // Banner opcional do evento (URL do storage, como o avatar).
        builder.Property(e => e.ImageUrl).HasMaxLength(500);
        builder.Property(e => e.CreatedAtUtc).IsRequired();
        builder.Property(e => e.UpdatedAtUtc).IsRequired();

        // Agenda de um local (e só os ativos dela, no caminho público).
        builder.HasIndex(e => new { e.ParkingLotId, e.IsActive });

        builder.HasOne(e => e.ParkingLot)
            .WithMany(lot => lot.Events)
            .HasForeignKey(e => e.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
