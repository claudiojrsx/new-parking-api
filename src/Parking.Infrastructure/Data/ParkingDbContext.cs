using Microsoft.EntityFrameworkCore;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data;

/// <summary>
/// Contexto base do Parking: o modelo (entidades e configurações) é um só
/// para os dois bancos suportados. Quem muda é o provider e o conjunto de
/// migrations, que vivem nos contextos derivados:
///
/// - <see cref="SqlServerParkingDbContext"/> — padrão (dev local e VPS paga),
///   migrations em <c>Data/Migrations/SqlServer</c>;
/// - <see cref="PostgresParkingDbContext"/> — variante gratuita Oracle ARM,
///   migrations em <c>Data/Migrations/Postgres</c>.
///
/// O restante da aplicação (repositórios, seed, Program.cs) depende só desta
/// classe base; a injeção de dependência registra a implementação certa
/// conforme <c>Database:Provider</c> (ver DependencyInjection).
///
/// REGRA DE OURO: toda mudança de modelo gera migration nos DOIS providers
/// (comandos exatos no README do backend, seção "Banco de dados: SQL Server
/// ou PostgreSQL").
/// </summary>
public abstract class ParkingDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<ParkingLot> ParkingLots => Set<ParkingLot>();
    public DbSet<PriceTable> PriceTables => Set<PriceTable>();
    public DbSet<Availability> Availabilities => Set<Availability>();
    public DbSet<OpeningHour> OpeningHours => Set<OpeningHour>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<ParkingLotEvent> ParkingLotEvents => Set<ParkingLotEvent>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<ParkingLotPhoto> ParkingLotPhotos => Set<ParkingLotPhoto>();
    public DbSet<MenuCategory> MenuCategories => Set<MenuCategory>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<MenuItemOptionGroup> MenuItemOptionGroups =>
        Set<MenuItemOptionGroup>();
    public DbSet<MenuItemOption> MenuItemOptions => Set<MenuItemOption>();
    public DbSet<PlaceCamera> PlaceCameras => Set<PlaceCamera>();
    public DbSet<CouponCampaign> CouponCampaigns => Set<CouponCampaign>();
    public DbSet<CouponClaim> CouponClaims => Set<CouponClaim>();
    public DbSet<UserFavorite> UserFavorites => Set<UserFavorite>();
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
    public DbSet<PlaceEvent> PlaceEvents => Set<PlaceEvent>();
    public DbSet<PointTransaction> PointTransactions => Set<PointTransaction>();
    public DbSet<ClientPayment> ClientPayments => Set<ClientPayment>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ReservationServiceItem> ReservationServices =>
        Set<ReservationServiceItem>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<StudioProfessional> StudioProfessionals => Set<StudioProfessional>();
    public DbSet<StudioProfessionalService> StudioProfessionalServices =>
        Set<StudioProfessionalService>();
    public DbSet<StudioProfessionalWorkingHour> StudioProfessionalWorkingHours =>
        Set<StudioProfessionalWorkingHour>();
    public DbSet<StudioTimeBlock> StudioTimeBlocks => Set<StudioTimeBlock>();
    public DbSet<MenuOrderSettings> MenuOrderSettings => Set<MenuOrderSettings>();
    public DbSet<MenuOrderTable> MenuOrderTables => Set<MenuOrderTable>();
    public DbSet<MenuOrderValidation> MenuOrderValidations =>
        Set<MenuOrderValidation>();
    public DbSet<MenuOrder> MenuOrders => Set<MenuOrder>();
    public DbSet<MenuOrderItem> MenuOrderItems => Set<MenuOrderItem>();
    public DbSet<MenuOrderItemOption> MenuOrderItemOptions =>
        Set<MenuOrderItemOption>();
    public DbSet<MenuOrderSplitPart> MenuOrderSplitParts =>
        Set<MenuOrderSplitPart>();

    /// <summary>Provider em uso, para logs (migrations, health).</summary>
    public abstract DatabaseProvider Provider { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ParkingDbContext).Assembly);

        if (Provider == DatabaseProvider.Postgres)
        {
            // A check constraint de vagas é escrita com colchetes na
            // configuração compartilhada (sintaxe do SQL Server, onde as
            // migrations existentes já a gravaram assim). No PostgreSQL
            // colchete não existe e as colunas são PascalCase entre aspas,
            // então a mesma regra é reescrita na sintaxe dele. Só o modelo
            // do Postgres muda — o do SQL Server continua idêntico ao das
            // migrations já aplicadas no banco do Claudio.
            modelBuilder.Entity<Availability>()
                .ToTable(table => table.HasCheckConstraint(
                    "CK_Availabilities_Range",
                    "\"AvailableSpots\" >= 0 AND \"AvailableSpots\" <= \"TotalSpots\""));

            // Mesmo motivo: o filtro dos índices únicos "um por conta"
            // (cupom/avaliação vinculados) é escrito com colchetes na
            // configuração compartilhada (SQL Server); no PostgreSQL a
            // coluna PascalCase precisa de aspas. Só o modelo do Postgres
            // muda — o do SQL Server continua idêntico ao das migrations.
            modelBuilder.Entity<CouponClaim>()
                .HasIndex(c => new { c.CampaignId, c.UserId }).IsUnique()
                .HasFilter("\"UserId\" IS NOT NULL");
            modelBuilder.Entity<Review>()
                .HasIndex(r => new { r.ParkingLotId, r.UserId }).IsUnique()
                .HasFilter("\"UserId\" IS NOT NULL");
            // Idem para o dedupe da central de alertas.
            modelBuilder.Entity<UserNotification>()
                .HasIndex(n => new { n.UserId, n.DedupeKey }).IsUnique()
                .HasFilter("\"DedupeKey\" IS NOT NULL");
            // Idem para o dedupe do livro-razão de pontos (um earn e um
            // spend por claim) e para a check constraint do saldo.
            modelBuilder.Entity<PointTransaction>()
                .HasIndex(t => t.CouponClaimId, "UX_PointTransactions_EarnClaim")
                .IsUnique()
                .HasFilter("\"CouponClaimId\" IS NOT NULL AND \"Type\" = 'earn'");
            modelBuilder.Entity<PointTransaction>()
                .HasIndex(t => t.CouponClaimId, "UX_PointTransactions_SpendClaim")
                .IsUnique()
                .HasFilter("\"CouponClaimId\" IS NOT NULL AND \"Type\" = 'spend'");
            modelBuilder.Entity<User>()
                .ToTable(table => table.HasCheckConstraint(
                    "CK_Users_PointsBalance_NonNegative",
                    "\"PointsBalance\" >= 0"));
            // Idem para o dedupe do earn da comanda digital (um ganho
            // por pedido entregue).
            modelBuilder.Entity<PointTransaction>()
                .HasIndex(t => t.MenuOrderId, "UX_PointTransactions_EarnMenuOrder")
                .IsUnique()
                .HasFilter("\"MenuOrderId\" IS NOT NULL AND \"Type\" = 'earn'");
        }

        if (Provider == DatabaseProvider.SqlServer)
        {
            // Agendamento de estúdio: no PostgreSQL excluir serviço/
            // profissional desvincula a reserva pelo SET NULL da FK.
            // No SQL Server isso seria multiple cascade paths (local →
            // reserva em cascade e local → categoria → serviço →
            // reserva em set null; idem via profissional) e a criação
            // da FK seria recusada — então lá as FKs são Restrict e a
            // Application desvincula explicitamente antes de excluir
            // (MenuService/StudioBookingService), com o mesmo efeito
            // visível: ServiceId/ProfessionalId null, snapshot intacto.
            modelBuilder.Entity<Reservation>()
                .HasOne(r => r.Service)
                .WithMany()
                .HasForeignKey(r => r.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Reservation>()
                .HasOne(r => r.Professional)
                .WithMany()
                .HasForeignKey(r => r.ProfessionalId)
                .OnDelete(DeleteBehavior.Restrict);
            // Idem para os itens do agendamento (vários serviços):
            // local → reserva → item em cascade + local → categoria →
            // serviço → item em set null seria multiple cascade paths.
            modelBuilder.Entity<ReservationServiceItem>()
                .HasOne(item => item.MenuItem)
                .WithMany()
                .HasForeignKey(item => item.MenuItemId)
                .OnDelete(DeleteBehavior.Restrict);
        }

        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>
/// Contexto do SQL Server (padrão). As migrations dele são as 4 históricas
/// do projeto, em <c>Data/Migrations/SqlServer</c>, com os mesmos IDs de
/// sempre — um banco que já as aplicou continua reconhecendo o histórico.
/// </summary>
public class SqlServerParkingDbContext(DbContextOptions<SqlServerParkingDbContext> options)
    : ParkingDbContext(options)
{
    public override DatabaseProvider Provider => DatabaseProvider.SqlServer;
}

/// <summary>
/// Contexto do PostgreSQL (variante gratuita Oracle Cloud Always Free).
/// Migrations próprias em <c>Data/Migrations/Postgres</c>, geradas do mesmo
/// modelo: uuid, boolean, numeric(10,2), time, timestamptz etc.
/// </summary>
public class PostgresParkingDbContext(DbContextOptions<PostgresParkingDbContext> options)
    : ParkingDbContext(options)
{
    public override DatabaseProvider Provider => DatabaseProvider.Postgres;
}
