using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class ParkingLotConfiguration : IEntityTypeConfiguration<ParkingLot>
{
    // Tipo e movimento são gravados como texto com os mesmos códigos da
    // API ("parking"/"beachKiosk"/"bar"/"pizzeria"/"cafe"/"beautyStudio"/
    // "iceCreamShop"/"bakery"/"perfumery"/"steakhouse",
    // "unknown"/"quiet"/...): o banco
    // fica legível numa consulta manual e o default da coluna já nasce no
    // formato certo para os registros antigos. Valor desconhecido no
    // banco (edição manual) cai no padrão em vez de quebrar a leitura.
    private static readonly ValueConverter<PlaceType, string> PlaceTypeConverter = new(
        type => type == PlaceType.BeachKiosk ? "beachKiosk"
            : type == PlaceType.Bar ? "bar"
            : type == PlaceType.Pizzeria ? "pizzeria"
            : type == PlaceType.Cafe ? "cafe"
            : type == PlaceType.BeautyStudio ? "beautyStudio"
            : type == PlaceType.IceCreamShop ? "iceCreamShop"
            : type == PlaceType.Bakery ? "bakery"
            : type == PlaceType.Perfumery ? "perfumery"
            : type == PlaceType.Steakhouse ? "steakhouse"
            : "parking",
        code => code == "beachKiosk" ? PlaceType.BeachKiosk
            : code == "bar" ? PlaceType.Bar
            : code == "pizzeria" ? PlaceType.Pizzeria
            : code == "cafe" ? PlaceType.Cafe
            : code == "beautyStudio" ? PlaceType.BeautyStudio
            : code == "iceCreamShop" ? PlaceType.IceCreamShop
            : code == "bakery" ? PlaceType.Bakery
            : code == "perfumery" ? PlaceType.Perfumery
            : code == "steakhouse" ? PlaceType.Steakhouse
            : PlaceType.Parking);

    private static readonly ValueConverter<PlaceApprovalStatus, string> ApprovalStatusConverter = new(
        status => status == PlaceApprovalStatus.Approved ? "approved"
            : status == PlaceApprovalStatus.Rejected ? "rejected"
            : status == PlaceApprovalStatus.Suspended ? "suspended"
            : "pending",
        code => code == "approved" ? PlaceApprovalStatus.Approved
            : code == "rejected" ? PlaceApprovalStatus.Rejected
            : code == "suspended" ? PlaceApprovalStatus.Suspended
            : PlaceApprovalStatus.Pending);

    private static readonly ValueConverter<LiveStatus, string> LiveStatusConverter = new(
        status => status == LiveStatus.Quiet ? "quiet"
            : status == LiveStatus.Moderate ? "moderate"
            : status == LiveStatus.Busy ? "busy"
            : "unknown",
        code => code == "quiet" ? LiveStatus.Quiet
            : code == "moderate" ? LiveStatus.Moderate
            : code == "busy" ? LiveStatus.Busy
            : LiveStatus.Unknown);

    // Etiquetas como JSON texto na coluna Tags (ex.: ["música ao vivo","petiscos"]).
    // Lista pequena (máx. 8 de até 30 caracteres): tabela filha seria
    // exagero, e a busca textual filtra em memória como já faz com
    // nome/bairro/descrição. O comparador garante que trocar a lista é
    // detectado como mudança (sem ele, o EF compararia por referência).
    private static readonly ValueConverter<List<string>, string> TagsConverter = new(
        tags => JsonSerializer.Serialize(tags, (JsonSerializerOptions?)null),
        json => JsonSerializer.Deserialize<List<string>>(json, (JsonSerializerOptions?)null)
            ?? new List<string>());

    private static readonly ValueComparer<List<string>> TagsComparer = new(
        (left, right) => left != null && right != null && left.SequenceEqual(right),
        tags => tags.Aggregate(0, (hash, tag) => HashCode.Combine(hash, tag.GetHashCode())),
        tags => tags.ToList());

    public void Configure(EntityTypeBuilder<ParkingLot> builder)
    {
        builder.ToTable("ParkingLots");
        builder.HasKey(p => p.Id);
        // Tipo do local; registros anteriores à etapa multi-tipo nascem
        // "parking" pelo default da coluna.
        builder.Property(p => p.Type).HasConversion(PlaceTypeConverter)
            .HasMaxLength(20).HasDefaultValue(PlaceType.Parking).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(120).IsRequired();
        builder.Property(p => p.Address).HasMaxLength(250).IsRequired();
        builder.Property(p => p.Neighborhood).HasMaxLength(80);
        // CEP normalizado "00000-000" (9 caracteres); null = não informado.
        builder.Property(p => p.PostalCode).HasMaxLength(9);
        builder.Property(p => p.Latitude).IsRequired();
        builder.Property(p => p.Longitude).IsRequired();
        builder.Property(p => p.Phone).HasMaxLength(20);
        builder.Property(p => p.WhatsApp).HasMaxLength(20);
        builder.Property(p => p.OpeningHours).HasMaxLength(120);
        builder.Property(p => p.PhotoUrl).HasMaxLength(500);
        // Flags gravadas como int; registros antigos nascem sem comodidades.
        builder.Property(p => p.Amenities).HasConversion<int>()
            .HasDefaultValue(Amenities.None).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(ParkingLot.MaxDescriptionLength);
        // Faixa de preço 1–4 (local que não é estacionamento); null = não informada/estacionamento.
        builder.Property(p => p.PriceLevel);
        builder.Property(p => p.LiveStatus).HasConversion(LiveStatusConverter)
            .HasMaxLength(20).HasDefaultValue(LiveStatus.Unknown).IsRequired();
        builder.Property(p => p.LiveStatusUpdatedAt);
        builder.Property(p => p.Tags).HasConversion(TagsConverter)
            .HasMaxLength(500).HasDefaultValueSql("'[]'").IsRequired()
            .Metadata.SetValueComparer(TagsComparer);
        builder.Property(p => p.IsActive).IsRequired();
        // Aprovação: registros anteriores nascem "approved" (grandfather);
        // local novo nasce "pending" pelo domínio.
        builder.Property(p => p.ApprovalStatus).HasConversion(ApprovalStatusConverter)
            .HasMaxLength(20).HasDefaultValue(PlaceApprovalStatus.Approved).IsRequired();
        builder.Property(p => p.RejectionReason).HasMaxLength(500);
        builder.Property(p => p.SubmittedAtUtc);
        builder.Property(p => p.ReviewedAtUtc);
        // Reservas de mesa/vaga: nascem desligadas, capacidade padrão 10
        // (defaults da coluna para os locais existentes).
        builder.Property(p => p.ReservationsEnabled)
            .HasDefaultValue(false).IsRequired();
        builder.Property(p => p.ReservationCapacity)
            .HasDefaultValue(ParkingLot.DefaultReservationCapacity).IsRequired();
        // Agenda do estúdio de beleza: nasce desligada, confirmação
        // automática ligada, passo 30 e antecedência 60 (defaults da
        // coluna para os locais existentes; só beautyStudio usa).
        builder.Property(p => p.StudioBookingEnabled)
            .HasDefaultValue(false).IsRequired();
        builder.Property(p => p.StudioAutoConfirm)
            .HasDefaultValue(true).IsRequired();
        builder.Property(p => p.StudioSlotStepMinutes)
            .HasDefaultValue(ParkingLot.DefaultStudioSlotStepMinutes)
            .IsRequired();
        builder.Property(p => p.StudioMinLeadMinutes)
            .HasDefaultValue(ParkingLot.DefaultStudioMinLeadMinutes)
            .IsRequired();
        builder.HasIndex(p => p.ApprovalStatus);
        builder.Property(p => p.CreatedAt).IsRequired();
        builder.Property(p => p.UpdatedAt).IsRequired();

        builder.HasIndex(p => p.OwnerId);
        // Índice para a busca por proximidade da semana 2.
        builder.HasIndex(p => new { p.Latitude, p.Longitude });
        // Índice para o filtro por tipo da busca pública.
        builder.HasIndex(p => p.Type);

        builder.HasOne(p => p.Owner)
            .WithMany(u => u.ParkingLots)
            .HasForeignKey(p => p.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.PriceTable)
            .WithOne(t => t.ParkingLot)
            .HasForeignKey<PriceTable>(t => t.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(p => p.Availability)
            .WithOne(a => a.ParkingLot)
            .HasForeignKey<Availability>(a => a.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
