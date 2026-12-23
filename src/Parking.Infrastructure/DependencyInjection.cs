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
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection não configurada. Veja o appsettings.Development.json e o README.");

        services.AddDbContext<ParkingDbContext>(options => options.UseSqlServer(connectionString));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));

        // Recuperação de senha: URL do front (link do e-mail) e SMTP.
        // Sem SMTP em Development, o link é impresso no console da API.
        var appOptions = configuration.GetSection(AppOptions.SectionName).Get<AppOptions>()
            ?? new AppOptions();
        var emailOptions = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()
            ?? new EmailOptions();
        services.AddSingleton(appOptions);
        services.AddSingleton(emailOptions);
        services.AddSingleton<IEmailSender>(provider => new SmtpEmailSender(
            emailOptions, isDevelopment,
            provider.GetRequiredService<ILogger<SmtpEmailSender>>()));

        services.AddScoped<DemoDataSeeder>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IParkingLotRepository, ParkingLotRepository>();
        services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        // Foto de capa em disco local (wwwroot/uploads/parking-lots).
        services.AddSingleton<IPhotoStorage>(_ => new LocalPhotoStorage(uploadsRootPath));

        return services;
    }
}
