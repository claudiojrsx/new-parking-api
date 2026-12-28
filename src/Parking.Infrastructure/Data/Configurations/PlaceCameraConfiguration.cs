using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class PlaceCameraConfiguration : IEntityTypeConfiguration<PlaceCamera>
{
    // Tipo gravado como texto com o mesmo código da API ("hls"/
    // "snapshot"), como o tipo do local: o banco fica legível numa
    // consulta manual. Valor desconhecido no banco (edição manual) cai
    // em "hls" em vez de quebrar a leitura.
    private static readonly ValueConverter<PlaceCameraKind, string> KindConverter = new(
        kind => kind == PlaceCameraKind.Snapshot ? "snapshot" : "hls",
        code => code == "snapshot" ? PlaceCameraKind.Snapshot : PlaceCameraKind.Hls);

    public void Configure(EntityTypeBuilder<PlaceCamera> builder)
    {
        builder.ToTable("PlaceCameras");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Name).HasMaxLength(PlaceCamera.MaxNameLength).IsRequired();
        builder.Property(c => c.StreamUrl)
            .HasMaxLength(PlaceCamera.MaxStreamUrlLength).IsRequired();
        builder.Property(c => c.Kind).HasConversion(KindConverter)
            .HasMaxLength(20).IsRequired();
        builder.Property(c => c.IsPublic).IsRequired();
        builder.Property(c => c.SortOrder).IsRequired();
        builder.Property(c => c.ConsentAcceptedAt);
        builder.Property(c => c.CreatedAtUtc).IsRequired();
        builder.Property(c => c.UpdatedAtUtc).IsRequired();

        // Câmeras ordenadas de um local (e públicas dele, no detalhe).
        builder.HasIndex(c => new { c.ParkingLotId, c.SortOrder });

        builder.HasOne(c => c.ParkingLot)
            .WithMany(lot => lot.Cameras)
            .HasForeignKey(c => c.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
