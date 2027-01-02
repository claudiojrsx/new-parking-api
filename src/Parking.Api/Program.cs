using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Parking.Api.Middleware;
using Parking.Api.Realtime;
using Parking.Application.Interfaces;
using Parking.Application.Services;
using Parking.Infrastructure;
using Parking.Infrastructure.Data;
using Parking.Infrastructure.Data.Seed;
using Parking.Infrastructure.Security;
using Parking.Infrastructure.Storage;

// Seed de demonstração (--seed) e migrations (--migrate) são comandos
// explícitos, nunca automáticos na subida normal. Os argumentos saem da
// lista antes do CreateBuilder para o provedor de configuração de linha
// de comando não tentar interpretá-los.
var seedRequested = args.Contains("--seed");
var migrateRequested = args.Contains("--migrate");
var builder = WebApplication.CreateBuilder(
    args.Where(a => a != "--seed" && a != "--migrate").ToArray());

// Porta do hospedeiro (Render injeta PORT e espera a API escutando
// nela): se PORT existir, escuta 0.0.0.0:$PORT, por cima do
// ASPNETCORE_URLS da imagem Docker. Sem PORT, nada muda — perfil http
// local continua na 5096 e o compose continua na 8080 da imagem.
var portValue = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(portValue))
{
    if (!int.TryParse(portValue.Trim(), out var port) || port is < 1 or > 65535)
        throw new InvalidOperationException(
            $"Variável de ambiente PORT inválida: \"{portValue}\". " +
            "Esperado um número de porta (ex.: 10000 no Render).");
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

// ----- Serviços da aplicação -----
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ParkingLotService>();
builder.Services.AddScoped<MetricsService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<CameraService>();
builder.Services.AddScoped<CouponService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AdminService>();
// Trava de plano do dono (gating essential/plus/pro/multi).
builder.Services.AddScoped<PlanGate>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<PushSubscriptionService>();
builder.Services.AddScoped<PushDeliveryService>();
builder.Services.AddScoped<PlaceEventService>();
builder.Services.AddScoped<PointsService>();
builder.Services.AddScoped<ReservationService>();
builder.Services.AddScoped<StudioBookingService>();
builder.Services.AddScoped<PlaceWeatherService>();
builder.Services.AddScoped<NightPlanService>();
builder.Services.AddScoped<MenuOrderService>();
// Trânsito TomTom público (config/tiles/tempo de carro, chave só no servidor).
builder.Services.AddScoped<TrafficService>();
// Freio de tentativas de validação da comanda (em memória, singleton).
builder.Services.AddSingleton<MenuOrderAttemptLimiter>();
// Cache em memória só para o limite anti-abuso dos eventos públicos
// (contagem por IP, sem gravar IP em banco nenhum).
builder.Services.AddMemoryCache();
// Relógio do "aberto agora" (o serviço converte para America/Sao_Paulo).
builder.Services.AddSingleton(TimeProvider.System);
// Fotos: Storage:Provider=Local (padrão) grava em
// wwwroot/uploads/parking-lots, servida como arquivo estático
// (photoUrl relativo /uploads/...); =S3 grava no bucket (R2) com URL
// absoluta. A pasta local é criada sempre: no modo S3 ela só serve
// foto antiga /uploads/... que ainda exista no disco.
var uploadsRootPath = Path.Combine(builder.Environment.ContentRootPath,
    "wwwroot", "uploads", "parking-lots");
Directory.CreateDirectory(uploadsRootPath);
builder.Services.AddInfrastructure(builder.Configuration, uploadsRootPath,
    builder.Environment.IsDevelopment());
builder.Services.AddControllers();

// Tempo real (SignalR): hub /hubs/realtime só empurra eventos para a
// conta logada (notificationCreated, reservationChanged, pointsChanged
// — ver RealtimeEvents). Payload em camelCase, igual ao resto da API.
// Instância única: sem backplane, o evento só chega em quem está
// conectado NESTA instância (limite documentado no README; escalar
// para várias instâncias pede backplane Redis — AddStackExchangeRedis).
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.PropertyNamingPolicy =
            JsonNamingPolicy.CamelCase);
builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();

// CORS: no deploy com reverse proxy o front é servido na mesma origem
// da API, então CORS nem entra no caminho. No combo gratuito o front
// fica em outro domínio (Cloudflare Pages) e o CORS é quem libera a
// conversa — inclusive a negociação do SignalR. As origens são
// configuráveis por ambiente, em dois formatos equivalentes:
// Cors__AllowedOrigins__0, __1... (lista, é o formato do render.yaml)
// ou Cors__AllowedOrigins com origens separadas por vírgula (formato
// antigo do compose). Se a lista existir, ela manda; o padrão é o
// Angular local. AllowCredentials é exigência do SignalR quando o
// cliente manda credenciais na negociação do hub (o nosso usa
// accessTokenFactory, sem cookies — mas com credenciais liberadas a
// negociação cross-origin do hub funciona nos dois modos). Seguro
// aqui porque as origens são uma lista fechada (nunca "*"): só a
// origem do front recebe o Access-Control-Allow-Credentials.
var corsOriginList = builder.Configuration
    .GetSection("Cors:AllowedOrigins").GetChildren()
    .Select(child => child.Value)
    .Where(value => !string.IsNullOrWhiteSpace(value))
    .SelectMany(value => value!.Split(',',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .ToArray();
var configuredCorsOrigins = corsOriginList.Length > 0
    ? corsOriginList
    : (builder.Configuration["Cors:AllowedOrigins"] ?? "http://localhost:4200")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
// App Capacitor: a WebView serve o front de uma origem local fixa —
// https://localhost no Android (androidScheme padrão) e
// capacitor://localhost no iOS. Sem liberar essas origens o APK
// instala e abre, mas toda chamada à API morre no CORS. Entram
// sempre, somadas às configuradas por ambiente, para o app funcionar
// sem depender de variável nova no painel de hospedagem.
var capacitorOrigins = new[]
{
    "https://localhost",
    "capacitor://localhost",
    "http://localhost",
};
var corsOrigins = configuredCorsOrigins
    .Concat(capacitorOrigins)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
builder.Services.AddCors(options => options.AddPolicy("AngularDev", policy => policy
    .WithOrigins(corsOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

// Atrás do reverse proxy (Caddy no deploy), o esquema/host/IP reais vêm
// nos headers X-Forwarded-*. Sem isso a API acha que toda requisição é
// http e o redirect para HTTPS entra em loop. As listas de proxies
// conhecidos são limpas porque o proxy roda na rede interna do Docker
// (IP variável) e a API não é exposta diretamente para a internet.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// ----- Autenticação JWT -----
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwtOptions.Key) || jwtOptions.Key.Length < 32)
    throw new InvalidOperationException(
        "Configure Jwt:Key com pelo menos 32 caracteres. Em desenvolvimento, veja o appsettings.Development.json; " +
        "em produção, use a variável de ambiente Jwt__Key.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // mantém "sub" como está no token
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        // Tempo real: navegador não manda header Authorization no
        // WebSocket, então o cliente SignalR (accessTokenFactory) manda
        // o JWT na query string como access_token. Aceito SOMENTE no
        // caminho do hub — nas rotas REST o token continua vindo só do
        // header (query em REST não autentica nada) e o token nunca é
        // logado. Padrão documentado do SignalR com JwtBearer.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken)
                    && path.StartsWithSegments("/hubs/realtime"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();

// ----- Swagger com botão Authorize (Bearer) -----
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Maré API",
        Version = "v1",
        Description = "Backend do Maré: busca pública de estacionamentos, quiosques de praia, bares, " +
                      "pizzarias, cafés, estúdios de beleza, sorveterias, padarias, perfumarias e churrascarias " +
                      "(sem login, /public/parking-lots — filtre por type=parking|beachKiosk|bar|pizzeria|cafe|beautyStudio|iceCreamShop|bakery|perfumery|steakhouse " +
                      "ou lista com OU, ex.: type=bar,pizzeria,cafe,iceCreamShop,bakery,steakhouse), área do dono " +
                      "com autenticação JWT e CRUD (/parking-lots) e conta opcional do visitante (/me: favoritos, " +
                      "cupons e avaliações sincronizados e central de alertas em /me/notifications; " +
                      "pegar cupom e avaliar aceitam JWT opcional; reservar mesa/vaga/horário exige login: " +
                      "POST /public/parking-lots/{id}/reservations e /me/reservations). " +
                      "Tempo real: hub SignalR /hubs/realtime (JWT via accessTokenFactory; eventos " +
                      "notificationCreated, reservationChanged e pointsChanged só para a própria conta). " +
                      "As rotas mantêm o nome histórico para todos os tipos."
    });

    var securityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Cole o token JWT retornado pelo /auth/login. Ex.: Bearer eyJ...",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    options.AddSecurityDefinition("Bearer", securityScheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement { [securityScheme] = Array.Empty<string>() });
});

var app = builder.Build();

// ----- Seed de demonstração (--seed): popula e encerra, sem subir o servidor -----
if (seedRequested)
{
    if (!app.Environment.IsDevelopment())
    {
        Console.Error.WriteLine(
            "Seed recusado: só roda em ambiente Development " +
            $"(ambiente atual: {app.Environment.EnvironmentName}). " +
            "Use o perfil http ou defina ASPNETCORE_ENVIRONMENT=Development.");
        Environment.ExitCode = 1;
        return;
    }

    // Seed continua só em Development. Com Storage:Provider=S3 ele
    // funciona igual — as fotos de exemplo sobem para o bucket
    // configurado (útil para testar o R2/MinIO localmente); com Local,
    // vão para wwwroot/uploads como sempre.
    var seedStorage = app.Services.GetRequiredService<StorageOptions>();
    if (seedStorage.IsS3)
        Console.WriteLine(
            "Storage S3 ativo: as fotos de exemplo do seed serão enviadas " +
            $"para o bucket \"{seedStorage.S3.Bucket}\".");

    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
    var result = await seeder.SeedAsync();
    Console.WriteLine("Seed de demonstração concluído.");
    Console.WriteLine(result.UserCreated
        ? $"Usuário demo criado: {result.DemoUserName} <{DemoDataSeeder.DemoEmail}>"
        : $"Usuário demo já existia: {result.DemoUserName} <{DemoDataSeeder.DemoEmail}>");
    Console.WriteLine($"Locais de exemplo criados: {result.LotsCreated}; " +
                      $"já existiam: {result.LotsAlreadyExisted} " +
                      $"(comodidades preenchidas em {result.AmenitiesFilled} que estavam sem nenhuma).");
    Console.WriteLine($"  Estacionamentos: {result.ParkingCreated} criados, " +
                      $"{result.ParkingAlreadyExisted} já existiam.");
    Console.WriteLine($"  Quiosques de praia: {result.BeachKiosksCreated} criados, " +
                      $"{result.BeachKiosksAlreadyExisted} já existiam.");
    Console.WriteLine($"  Bares: {result.BarsCreated} criados, " +
                      $"{result.BarsAlreadyExisted} já existiam.");
    Console.WriteLine($"  Pizzarias: {result.PizzeriasCreated} criadas, " +
                      $"{result.PizzeriasAlreadyExisted} já existiam.");
    Console.WriteLine($"  Cafés: {result.CafesCreated} criados, " +
                      $"{result.CafesAlreadyExisted} já existiam.");
    Console.WriteLine($"  Estúdios de beleza: {result.BeautyStudiosCreated} criados, " +
                      $"{result.BeautyStudiosAlreadyExisted} já existiam.");
    Console.WriteLine($"  Sorveterias: {result.IceCreamShopsCreated} criadas, " +
                      $"{result.IceCreamShopsAlreadyExisted} já existiam.");
    Console.WriteLine($"  Padarias: {result.BakeriesCreated} criadas, " +
                      $"{result.BakeriesAlreadyExisted} já existiam.");
    Console.WriteLine($"  Perfumarias: {result.PerfumeriesCreated} criadas, " +
                      $"{result.PerfumeriesAlreadyExisted} já existiam.");
    Console.WriteLine(result.ReviewsCreated > 0
        ? $"Avaliações de exemplo geradas: {result.ReviewsCreated} avaliações fictícias dos últimos 60 dias " +
          "(só nos locais que ainda não tinham nenhuma)."
        : "Avaliações de exemplo: todos os exemplos já tinham avaliações, nada foi gerado de novo.");
    Console.WriteLine(result.PhotosCreated > 0
        ? $"Galeria de exemplo gerada: {result.PhotosCreated} fotos fictícias em " +
          $"{result.PhotoLotsFilled} locais de exemplo."
        : "Galeria de exemplo: os exemplos já tinham fotos, nada foi gerado de novo.");
    Console.WriteLine(result.MenusCreated > 0
        ? $"Cardápios de exemplo gerados: {result.MenusCreated} cardápios " +
          $"({result.MenuItemsCreated} itens) nos locais de exemplo com cardápio/serviços " +
          "(só onde ainda não havia cardápio)."
        : "Cardápios de exemplo: os locais de exemplo já tinham cardápio/serviços, nada foi gerado de novo.");
    Console.WriteLine(result.CamerasCreated > 0
        ? $"Câmeras de demonstração criadas: {result.CamerasCreated} câmera(s) pública(s) " +
          "(stream HLS de teste da Mux) num estacionamento e num quiosque de exemplo " +
          "(só onde ainda não havia câmera nenhuma)."
        : "Câmeras de demonstração: os locais de exemplo já tinham câmera, nada foi gerado de novo.");
    Console.WriteLine(result.CouponsCreated > 0
        ? $"Cupons de exemplo criados: {result.CouponsCreated} campanha(s) ativa(s) " +
          "(primeiro local de exemplo de cada tipo, válidas por 60 dias; " +
          "só onde ainda não havia campanha nenhuma)."
        : "Cupons de exemplo: os locais de exemplo já tinham campanha, nada foi gerado de novo.");
    Console.WriteLine(result.RewardsCreated > 0
        ? "Recompensa de fidelidade de exemplo criada: 1 campanha com custo de 50 pontos " +
          "num estacionamento de exemplo (válida por 60 dias; sem pontos fictícios e sem avisos)."
        : "Recompensa de fidelidade de exemplo: os locais de exemplo já tinham recompensa, nada foi criado de novo.");
    Console.WriteLine(result.ReservationsEnabledCount > 0
        ? $"Reservas de exemplo ligadas: {result.ReservationsEnabledCount} local(is) " +
          "(2 primeiros de cada tipo reservável de exemplo, capacidades 10/8/6/8/6/4/6/6; perfumaria sem reserva; " +
          "só onde ainda estava desligado, sem reserva fictícia)."
        : "Reservas de exemplo: os locais de exemplo já estavam com reservas ligadas, nada foi alterado.");
    Console.WriteLine(result.StudioProfessionalsCreated > 0
        ? $"Agenda do estúdio de exemplo criada: {result.StudioProfessionalsCreated} profissionais " +
          "no primeiro estúdio de beleza, com jornada e agenda ligada (confirmação automática; " +
          "só onde ainda não havia profissional nenhum, sem agendamento fictício)."
        : "Agenda do estúdio de exemplo: o estúdio de exemplo já tinha profissionais, nada foi criado de novo.");
    Console.WriteLine(result.PlaceEventsCreated > 0
        ? $"Agenda de eventos de exemplo criada: {result.PlaceEventsCreated} evento(s) " +
          "(semanais + únicos com data do seed, nos locais que não são estacionamento e num estacionamento; " +
          "só onde ainda não havia evento nenhum, sem gerar avisos)."
        : "Agenda de eventos de exemplo: os locais de exemplo já tinham eventos, nada foi gerado de novo.");
    Console.WriteLine(result.EventsCreated > 0
        ? $"Histórico de métricas de exemplo gerado: {result.EventsCreated} eventos dos últimos 30 dias " +
          "(só nos locais que ainda não tinham nenhum)."
        : "Histórico de métricas: todos os exemplos já tinham eventos, nada foi gerado de novo.");
    Console.WriteLine(result.MenuOrderTablesCreated > 0
        ? $"Comanda digital de exemplo ligada: {result.MenuOrderTablesCreated} mesa(s) " +
          $"no primeiro quiosque de exemplo, código de demonstração " +
          $"{DemoDataSeeder.DemoMenuOrderCode}, Pix fictício optional " +
          $"{DemoDataSeeder.DemoPixKey}, item com Tamanho/Adicionais e " +
          "outro com estoque finito (só Development; só onde ainda não " +
          "havia mesa nenhuma, sem pedido fictício)."
        : "Comanda digital de exemplo: o quiosque de exemplo já tinha mesas, nada foi criado de novo.");
    Console.WriteLine($"Para editar os exemplos, entre no front com {DemoDataSeeder.DemoEmail} / {DemoDataSeeder.DemoPassword} " +
                      "(conta de demonstração local — apague ou troque a senha antes de qualquer uso real).");
    return;
}

// ----- Migrations: comando explícito (--migrate) ou opt-in por ambiente ----
// Nunca aplicadas sem o Claudio saber: ou ele roda --migrate uma vez, ou
// liga Database__ApplyMigrations=true no ambiente (é o que o pacote de
// deploy faz no .env do servidor). Fora isso, a subida normal não toca
// no schema. Ver README do pacote de deploy (parking-deploy).
async Task ApplyMigrationsAsync()
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ParkingDbContext>();
    var logger = scope.ServiceProvider
        .GetRequiredService<ILoggerFactory>().CreateLogger("Migrations");

    // O banco pode demorar alguns segundos para aceitar conexão na
    // primeira subida do compose; tenta por até ~1 minuto antes de falhar.
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Count == 0)
            {
                logger.LogInformation(
                    "Migrations ({Provider}): banco já está atualizado, nada a aplicar.",
                    db.Provider.DisplayName());
                return;
            }

            logger.LogInformation("Migrations pendentes no {Provider} ({Count}): {Pending}",
                db.Provider.DisplayName(), pending.Count, string.Join(", ", pending));
            await db.Database.MigrateAsync();
            logger.LogInformation("Migrations aplicadas com sucesso no {Provider}.",
                db.Provider.DisplayName());
            return;
        }
        catch (Exception ex) when (attempt < 12)
        {
            logger.LogWarning(
                "Banco ainda não respondeu (tentativa {Attempt}/12): {Message}. Nova tentativa em 5s...",
                attempt, ex.Message);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }
}

if (migrateRequested)
{
    await ApplyMigrationsAsync();
    Console.WriteLine("Migrations concluídas. Encerrando sem subir o servidor.");
    return;
}

if (builder.Configuration.GetValue("Database:ApplyMigrations", false))
{
    await ApplyMigrationsAsync();
}

// Avisos push no celular: log único na subida dizendo se o Web Push
// está ligado (chaves VAPID configuradas) ou desligado gracioso (sem
// WebPush__PublicKey/PrivateKey/Subject a API sobe igual e o front
// esconde a opção). Configuração parcial/inválida nem chega aqui:
// WebPushOptions.Validate recusa a subida nomeando a variável.
{
    var pushSender = app.Services.GetRequiredService<IPushNotificationSender>();
    var pushLogger = app.Services.GetRequiredService<ILoggerFactory>()
        .CreateLogger("WebPush");
    if (pushSender.IsEnabled)
        pushLogger.LogInformation(
            "Web Push ligado: avisos da central também vão para o celular " +
            "das contas com assinatura push.");
    else
        pushLogger.LogInformation(
            "Web Push desligado: WebPush__PublicKey, WebPush__PrivateKey e " +
            "WebPush__Subject não configuradas. A API sobe normal e os " +
            "avisos seguem só na central/SignalR (ver README, seção Avisos " +
            "push no celular).");
}

// Trânsito TomTom: log único na subida dizendo se a camada está
// ligada (chave configurada) ou desligada graciosa — nunca o valor da
// chave. Sem TomTom__ApiKey a API sobe igual, /public/traffic/config
// responde enabled=false e o front esconde a camada.
{
    var trafficProvider = app.Services.GetRequiredService<ITrafficProvider>();
    var trafficLogger = app.Services.GetRequiredService<ILoggerFactory>()
        .CreateLogger("TomTom");
    if (trafficProvider.Enabled)
        trafficLogger.LogInformation(
            "Trânsito TomTom ligado: tiles de fluxo/incidentes e tempo de " +
            "carro em /public/traffic/* (chave só no servidor).");
    else
        trafficLogger.LogInformation(
            "Trânsito TomTom desligado: TomTom__ApiKey não configurada. " +
            "A API sobe normal e /public/traffic/config responde " +
            "enabled=false (ver README, seção Trânsito TomTom).");
}

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();

// Swagger só em Development: em produção a documentação interativa da
// API não fica exposta na internet (decisão do pacote de deploy).
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Em Development a API roda em http (perfil http, porta 5096) para o Angular
// consumir sem redirect — redirect quebra o preflight do CORS.
// Em produção atrás do Caddy, quem força HTTPS é o proxy (a API só recebe
// http na rede interna); o pacote de deploy desliga este redirect com
// HttpsRedirection__Enabled=false para não criar loop nem quebrar o
// healthcheck interno. Sem proxy na frente, deixe ligado (padrão).
if (!app.Environment.IsDevelopment()
    && builder.Configuration.GetValue("HttpsRedirection:Enabled", true))
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles(); // fotos locais/antigas em /uploads/parking-lots/... (no modo S3, foto nova vem do bucket)
app.UseCors("AngularDev");
app.UseAuthentication();
// Conta bloqueada pela administração: token já emitido deixa de valer
// (403) em qualquer rota autenticada — bloquear precisa ter efeito
// imediato, não só no próximo login. Anônimo não é afetado.
app.Use(async (context, next) =>
{
    var sub = context.User.FindFirstValue(
        System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub);
    if (context.User.Identity?.IsAuthenticated == true
        && Guid.TryParse(sub, out var userId))
    {
        var users = context.RequestServices
            .GetRequiredService<Parking.Application.Interfaces.IUserRepository>();
        var user = await users.GetByIdAsync(userId, context.RequestAborted);
        if (user is { IsBlocked: true })
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(
                "{\"error\":\"Sua conta foi bloqueada pela administração da Maré.\"}");
            return;
        }
    }
    await next();
});
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { name = "Maré API", status = "ok" }));

// Saúde para o healthcheck do Docker/proxy/Render: confirma que a API
// subiu E que o banco configurado (SQL Server ou PostgreSQL) responde.
// Sem autenticação e sem expor detalhe interno além dos providers em
// uso (banco e storage de fotos — ajuda a conferir o deploy gratuito:
// provider Postgres + storage S3).
app.MapGet("/health", async (ParkingDbContext db, StorageOptions storage,
    CancellationToken cancellationToken) =>
{
    var provider = db.Provider.ToString();
    var storageProvider = storage.IsS3 ? "S3" : "Local";
    try
    {
        var canConnect = await db.Database.CanConnectAsync(cancellationToken);
        return canConnect
            ? Results.Ok(new { status = "ok", database = "ok", provider, storage = storageProvider })
            : Results.Json(new { status = "degraded", database = "unreachable", provider, storage = storageProvider },
                statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        return Results.Json(new { status = "degraded", database = "unreachable", provider, storage = storageProvider },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapControllers();

// Hub de tempo real (SignalR): autenticado com o JWT de sempre
// (access_token na query só neste caminho — ver JwtBearer acima) e
// conta bloqueada/excluída abortada na conexão (ver RealtimeHub).
// Em produção o reverse proxy precisa repassar /hubs (WebSocket) para
// a API, igual às outras rotas — ver README, seção Tempo real.
app.MapHub<RealtimeHub>("/hubs/realtime");

app.Run();
