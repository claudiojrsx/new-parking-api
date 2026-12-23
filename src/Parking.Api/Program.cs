using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Parking.Api.Middleware;
using Parking.Application.Services;
using Parking.Infrastructure;
using Parking.Infrastructure.Data.Seed;
using Parking.Infrastructure.Security;

// Seed de demonstração é comando explícito (--seed), nunca automático na
// subida normal. O argumento sai da lista antes do CreateBuilder para o
// provedor de configuração de linha de comando não tentar interpretá-lo.
var seedRequested = args.Contains("--seed");
var builder = WebApplication.CreateBuilder(args.Where(a => a != "--seed").ToArray());

// ----- Serviços da aplicação -----
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ParkingLotService>();
// Relógio do "aberto agora" (o serviço converte para America/Sao_Paulo).
builder.Services.AddSingleton(TimeProvider.System);
// Fotos de capa ficam em wwwroot/uploads/parking-lots e são servidas
// como arquivo estático (photoUrl relativo /uploads/...).
var uploadsRootPath = Path.Combine(builder.Environment.ContentRootPath,
    "wwwroot", "uploads", "parking-lots");
Directory.CreateDirectory(uploadsRootPath);
builder.Services.AddInfrastructure(builder.Configuration, uploadsRootPath,
    builder.Environment.IsDevelopment());
builder.Services.AddControllers();

// CORS para o Angular local (parking-admin). Ajuste as origens em produção.
builder.Services.AddCors(options => options.AddPolicy("AngularDev", policy => policy
    .WithOrigins("http://localhost:4200")
    .AllowAnyHeader()
    .AllowAnyMethod()));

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
    });
builder.Services.AddAuthorization();

// ----- Swagger com botão Authorize (Bearer) -----
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Parking API",
        Version = "v1",
        Description = "Backend do Parking: busca pública de estacionamentos (sem login, /public/parking-lots) " +
                      "e área do dono com autenticação JWT e CRUD (/parking-lots)."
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

    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
    var result = await seeder.SeedAsync();
    Console.WriteLine("Seed de demonstração concluído.");
    Console.WriteLine(result.UserCreated
        ? $"Usuário demo criado: {DemoDataSeeder.DemoName} <{DemoDataSeeder.DemoEmail}>"
        : $"Usuário demo já existia: {DemoDataSeeder.DemoName} <{DemoDataSeeder.DemoEmail}>");
    Console.WriteLine($"Estacionamentos de exemplo criados: {result.LotsCreated}; " +
                      $"já existiam: {result.LotsAlreadyExisted} " +
                      $"(comodidades preenchidas em {result.AmenitiesFilled} que estavam sem nenhuma).");
    Console.WriteLine($"Para editar os exemplos, entre no front com {DemoDataSeeder.DemoEmail} / {DemoDataSeeder.DemoPassword} " +
                      "(conta de demonstração local — apague ou troque a senha antes de qualquer uso real).");
    return;
}

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Em Development a API roda em http (perfil http, porta 5096) para o Angular
// consumir sem redirect — redirect quebra o preflight do CORS.
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles(); // fotos de capa em /uploads/parking-lots/...
app.UseCors("AngularDev");
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { name = "Parking API", status = "ok" }));
app.MapControllers();

app.Run();
