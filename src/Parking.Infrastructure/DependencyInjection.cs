using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Parking.Application.Interfaces;
using Parking.Infrastructure.Data;
using Parking.Infrastructure.Data.Seed;
using Parking.Infrastructure.Email;
using Parking.Infrastructure.Repositories;
using Parking.Infrastructure.Security;
using Parking.Infrastructure.Storage;

namespace Parking.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services,
        IConfiguration configuration, string uploadsRootPath, bool isDevelopment)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection não configurada. Em desenvolvimento, veja o " +
                "appsettings.Development.json; em produção, a variável de ambiente " +
                "ConnectionStrings__DefaultConnection (ver README do pacote de deploy).");

        // Dois providers, um modelo só: Database:Provider escolhe o banco
        // (ausente = SqlServer, o padrão de sempre; "Postgres" = variante
        // gratuita Oracle). Valor inválido falha aqui, na subida, com
        // mensagem clara. O resto da aplicação depende só da classe base
        // ParkingDbContext; as migrations de cada provider vivem em
        // Data/Migrations/SqlServer e Data/Migrations/Postgres.
        var provider = DatabaseProviderExtensions.ReadFromConfiguration(configuration);
        switch (provider)
        {
            case DatabaseProvider.Postgres:
                services.AddDbContext<ParkingDbContext, PostgresParkingDbContext>(
                    options => options.UseNpgsql(connectionString));
                break;
            default:
                services.AddDbContext<ParkingDbContext, SqlServerParkingDbContext>(
                    options => options.UseSqlServer(connectionString));
                break;
        }
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));

        // Recuperação de senha: URL do front (link do e-mail) e SMTP.
        // Sem SMTP em Development, o link é impresso no console da API.
        var appOptions = configuration.GetSection(AppOptions.SectionName).Get<AppOptions>()
            ?? new AppOptions();
        var emailOptions = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()
            ?? new EmailOptions();
        services.AddSingleton(appOptions);
        // Administração da Maré: e-mails admin só da configuração do
        // servidor (Admin:Emails / Admin__Emails__0...). Lista vazia =
        // ninguém é admin; nenhum e-mail real vai no código/appsettings.
        var adminOptions = configuration.GetSection(AdminOptions.SectionName)
            .Get<AdminOptions>() ?? new AdminOptions();
        services.AddSingleton(adminOptions);
        services.AddSingleton(emailOptions);
        services.AddSingleton<IEmailSender>(provider => new SmtpEmailSender(
            emailOptions, isDevelopment,
            provider.GetRequiredService<ILogger<SmtpEmailSender>>()));

        services.AddScoped<DemoDataSeeder>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IParkingLotRepository, ParkingLotRepository>();
        services.AddScoped<IParkingLotEventRepository, ParkingLotEventRepository>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IMenuRepository, MenuRepository>();
        services.AddScoped<IPlaceCameraRepository, PlaceCameraRepository>();
        services.AddScoped<ICouponRepository, CouponRepository>();
        services.AddScoped<IFavoriteRepository, FavoriteRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IPlaceEventRepository, PlaceEventRepository>();
        services.AddScoped<IPointsRepository, PointsRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        // Foto de capa em disco local (wwwroot/uploads/parking-lots).
        services.AddSingleton<IPhotoStorage>(_ => new LocalPhotoStorage(uploadsRootPath));

        return services;
    }
}
