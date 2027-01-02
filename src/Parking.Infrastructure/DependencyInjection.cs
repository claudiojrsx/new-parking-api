using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Parking.Application.Interfaces;
using Parking.Infrastructure.Data;
using Parking.Infrastructure.Data.Seed;
using Parking.Infrastructure.Email;
using Parking.Infrastructure.Push;
using Parking.Infrastructure.Repositories;
using Parking.Infrastructure.Security;
using Parking.Infrastructure.Storage;
using Parking.Infrastructure.Traffic;
using Parking.Infrastructure.Weather;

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
        // Login com Google: Client ID só da configuração
        // (GoogleAuth__ClientId no Render). Vazio = botão escondido.
        var googleAuthOptions = configuration.GetSection(GoogleAuthOptions.SectionName)
            .Get<GoogleAuthOptions>() ?? new GoogleAuthOptions();
        services.AddSingleton(googleAuthOptions);
        services.AddScoped<IGoogleIdentityVerifier, GoogleIdentityVerifier>();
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
        services.AddScoped<IClientPaymentRepository, ClientPaymentRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IStudioRepository, StudioRepository>();
        services.AddScoped<IMenuOrderRepository, MenuOrderRepository>();
        services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();

        // Avisos push no celular (Web Push/VAPID): chaves só do ambiente
        // (WebPush__PublicKey/PrivateKey/Subject). Sem nenhuma, push
        // desligado gracioso; parcial/inválida recusa a subida nomeando
        // a variável, sem vazar valor (ver WebPushOptions). O remetente
        // é singleton (um HttpClient para o processo) e nunca lança:
        // falha de push vira PushSendOutcome.Failed/Gone.
        var webPushOptions = configuration.GetSection(WebPushOptions.SectionName)
            .Get<WebPushOptions>() ?? new WebPushOptions();
        webPushOptions.Validate();
        services.AddSingleton(webPushOptions);
        services.AddSingleton<IPushNotificationSender, WebPushNotificationSender>();
        services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();

        // Fotos (galeria + cardápio): Storage:Provider escolhe o destino.
        // Local (padrão) = disco em wwwroot/uploads, URL /uploads/... —
        // desenvolvimento e deploy com volume, comportamento de sempre.
        // S3 = storage de objetos compatível com S3 (Cloudflare R2 no
        // combo gratuito Render+Neon+R2, sem disco persistente), URL
        // absoluta do bucket. Configuração inválida/incompleta falha
        // aqui, na subida, nomeando a variável que falta.
        var storageOptions = configuration.GetSection(StorageOptions.SectionName)
            .Get<StorageOptions>() ?? new StorageOptions();
        storageOptions.Validate();
        services.AddSingleton(storageOptions);
        if (storageOptions.IsS3)
        {
            services.AddSingleton<IPhotoStorage>(provider => new S3PhotoStorage(
                storageOptions.S3,
                provider.GetRequiredService<ILogger<S3PhotoStorage>>()));
        }
        else
        {
            services.AddSingleton<IPhotoStorage>(_ => new LocalPhotoStorage(uploadsRootPath));
        }

        // Clima e condição do mar do quiosque (Open-Meteo Forecast +
        // Marine, sem chave): HttpClient tipado com timeout curto e
        // User-Agent identificando a Maré. As URLs base são
        // configuráveis (Weather:ForecastBaseUrl/MarineBaseUrl) só para
        // stub em teste/troca de fonte — o padrão é o público e nenhuma
        // variável nova é obrigatória em produção. RemoveAllLoggers:
        // o log padrão do IHttpClientFactory registraria a URL com as
        // coordenadas da grade; o provider loga só fonte e erro.
        var weatherOptions = configuration.GetSection(WeatherOptions.SectionName)
            .Get<WeatherOptions>() ?? new WeatherOptions();
        services.AddSingleton(weatherOptions);
        services.AddHttpClient<IPlaceWeatherProvider, OpenMeteoWeatherProvider>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mare-API/1.0");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            })
            .RemoveAllLoggers();

        // Trânsito TomTom (tiles de fluxo/incidentes + tempo de carro):
        // chave SÓ do servidor (TomTom:ApiKey / TomTom__ApiKey, painel
        // do Render). Sem chave, trânsito desligado gracioso — config
        // público responde enabled=false e a API sobe normal. HttpClient
        // tipado com teto de 10 s (timeout curto por chamada no
        // provider) e User-Agent identificando a Maré. RemoveAllLoggers
        // é obrigatório aqui: o log padrão do IHttpClientFactory
        // registraria a URL da TomTom COM A CHAVE na query; o provider
        // loga só chamada/status/tipo de erro, sem URL nem chave.
        var tomTomOptions = configuration.GetSection(TomTomOptions.SectionName)
            .Get<TomTomOptions>() ?? new TomTomOptions();
        services.AddSingleton(tomTomOptions);
        services.AddHttpClient<ITrafficProvider, TomTomTrafficProvider>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(10);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mare-API/1.0");
            })
            .RemoveAllLoggers();

        return services;
    }
}
