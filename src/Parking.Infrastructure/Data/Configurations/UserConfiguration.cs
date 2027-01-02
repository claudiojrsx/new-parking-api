using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    // Status do acesso de dono gravado como texto com os códigos da API
    // ("none"/"pending"/"approved"/"rejected"), mesmo padrão da aprovação
    // de local em ParkingLotConfiguration.
    private static readonly ValueConverter<OwnerAccessStatus, string>
        OwnerAccessStatusConverter = new(
            status => status == OwnerAccessStatus.Pending ? "pending"
                : status == OwnerAccessStatus.Approved ? "approved"
                : status == OwnerAccessStatus.Rejected ? "rejected"
                : "none",
            code => code == "pending" ? OwnerAccessStatus.Pending
                : code == "approved" ? OwnerAccessStatus.Approved
                : code == "rejected" ? OwnerAccessStatus.Rejected
                : OwnerAccessStatus.None);

    // Tipo pretendido na solicitação de dono, também como código da API;
    // null = nunca solicitou.
    private static readonly ValueConverter<PlaceType?, string?>
        OwnerRequestPlaceTypeConverter = new(
            type => type == PlaceType.BeachKiosk ? "beachKiosk"
                : type == PlaceType.Bar ? "bar"
                : type == PlaceType.Pizzeria ? "pizzeria"
                : type == PlaceType.Cafe ? "cafe"
                : type == PlaceType.BeautyStudio ? "beautyStudio"
                : type == PlaceType.IceCreamShop ? "iceCreamShop"
                : type == PlaceType.Bakery ? "bakery"
                : type == PlaceType.Perfumery ? "perfumery"
                : type == PlaceType.Steakhouse ? "steakhouse"
                : type == PlaceType.Parking ? "parking"
                : null,
            code => code == "beachKiosk" ? PlaceType.BeachKiosk
                : code == "bar" ? PlaceType.Bar
                : code == "pizzeria" ? PlaceType.Pizzeria
                : code == "cafe" ? PlaceType.Cafe
                : code == "beautyStudio" ? PlaceType.BeautyStudio
                : code == "iceCreamShop" ? PlaceType.IceCreamShop
                : code == "bakery" ? PlaceType.Bakery
                : code == "perfumery" ? PlaceType.Perfumery
                : code == "steakhouse" ? PlaceType.Steakhouse
                : code == "parking" ? PlaceType.Parking
                : null);

    // Plano da conta gravado como texto com os códigos da API
    // ("essential"/"plus"/"pro"/"multi"), mesmo padrão do status de
    // dono acima. Código desconhecido no banco cai para essential —
    // nunca libera recurso pago por engano.
    private static readonly ValueConverter<AccountPlan, string>
        PlanConverter = new(
            plan => plan == AccountPlan.Plus ? "plus"
                : plan == AccountPlan.Pro ? "pro"
                : plan == AccountPlan.Multi ? "multi"
                : "essential",
            code => code == "plus" ? AccountPlan.Plus
                : code == "pro" ? AccountPlan.Pro
                : code == "multi" ? AccountPlan.Multi
                : AccountPlan.Essential);

    public void Configure(EntityTypeBuilder<User> builder)
    {
        // Saldo de pontos nunca negativo — última rede depois do lock
        // da linha do usuário nas trocas simultâneas. A sintaxe aqui é a
        // do SQL Server; no PostgreSQL o ParkingDbContext reescreve com
        // aspas, mesmo desenho da check constraint de vagas.
        builder.ToTable("Users", table => table.HasCheckConstraint(
            "CK_Users_PointsBalance_NonNegative", "[PointsBalance] >= 0"));
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Name).HasMaxLength(120).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(180).IsRequired();
        builder.HasIndex(u => u.Email).IsUnique();
        builder.Property(u => u.PasswordHash).HasMaxLength(300).IsRequired();
        builder.Property(u => u.CreatedAt).IsRequired();
        // Foto de perfil (migration AddUserAvatar): URL pública ou null
        // (sem foto); mesmo teto das demais URLs de foto (500).
        builder.Property(u => u.AvatarUrl).HasMaxLength(500);
        builder.Property(u => u.GoogleSubject).HasMaxLength(255);
        builder.HasIndex(u => u.GoogleSubject).IsUnique();
        builder.Property(u => u.IsBlocked).HasDefaultValue(false).IsRequired();
        builder.Property(u => u.BlockedAtUtc);
        // Acesso de dono: contas anteriores nascem "none" pelo default da
        // coluna; quem já tinha local vira "approved" no UPDATE de
        // grandfather da migration AddOwnerAccess. A última solicitação
        // fica na própria conta (sem tabela separada).
        builder.Property(u => u.OwnerAccessStatus)
            .HasConversion(OwnerAccessStatusConverter)
            .HasMaxLength(20).HasDefaultValue(OwnerAccessStatus.None).IsRequired();
        builder.HasIndex(u => u.OwnerAccessStatus);
        builder.Property(u => u.OwnerRequestEstablishmentName).HasMaxLength(120);
        builder.Property(u => u.OwnerRequestPlaceType)
            .HasConversion(OwnerRequestPlaceTypeConverter).HasMaxLength(20);
        builder.Property(u => u.OwnerRequestCity).HasMaxLength(80);
        builder.Property(u => u.OwnerRequestPhone).HasMaxLength(20);
        builder.Property(u => u.OwnerRejectionReason).HasMaxLength(500);
        builder.Property(u => u.OwnerRequestedAtUtc);
        builder.Property(u => u.OwnerReviewedAtUtc);

        // Plano da conta (gating de recursos do dono): contas
        // existentes e novas nascem "essential" pelo default da
        // coluna (migration AddUserPlan) e a validade nasce null
        // (sem prazo). Conteúdo já criado continua válido/visível —
        // a trava é em criar/editar/ativar novo (grandfather).
        builder.Property(u => u.Plan)
            .HasConversion(PlanConverter)
            .HasMaxLength(20).HasDefaultValue(AccountPlan.Essential).IsRequired();
        builder.Property(u => u.PlanExpiresAtUtc);

        // Preferências da central de alertas: nascem ligadas (default no
        // banco para as contas existentes entrarem recebendo avisos).
        builder.Property(u => u.NotifyCoupons).HasDefaultValue(true).IsRequired();
        builder.Property(u => u.NotifyMovement).HasDefaultValue(true).IsRequired();
        builder.Property(u => u.NotifyDecisions).HasDefaultValue(true).IsRequired();
        builder.Property(u => u.NotifyEvents).HasDefaultValue(true).IsRequired();
        builder.Property(u => u.NotifyPoints).HasDefaultValue(true).IsRequired();
        builder.Property(u => u.NotifyReservations).HasDefaultValue(true).IsRequired();
        builder.Property(u => u.NotifyAdmin).HasDefaultValue(true).IsRequired();

        // Saldo materializado de pontos de fidelidade (earn − spend do
        // livro-razão); contas existentes nascem zeradas pelo default.
        builder.Property(u => u.PointsBalance).HasDefaultValue(0).IsRequired();
    }
}
