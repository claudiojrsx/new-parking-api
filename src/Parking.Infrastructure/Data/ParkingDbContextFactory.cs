using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Parking.Infrastructure.Data;

/// <summary>
/// Factories de design-time: permitem gerar/aplicar migrations com o
/// dotnet-ef sem subir a API, uma para cada provider. Como há dois
/// contextos no mesmo assembly, os comandos do dotnet-ef precisam dizer
/// qual: <c>--context SqlServerParkingDbContext</c> ou
/// <c>--context PostgresParkingDbContext</c> (comandos completos no README
/// do backend, seção "Banco de dados: SQL Server ou PostgreSQL").
///
/// A connection string é resolvida nesta ordem, para a migration ir para o
/// mesmo banco que a API usa:
/// 1. Variável de ambiente PARKING_CONNECTION_STRING
/// 2. Variável de ambiente ConnectionStrings__DefaultConnection
/// 3. ConnectionStrings:DefaultConnection do appsettings.Development.json
///    (e depois do appsettings.json) do projeto Parking.Api
/// Sem nenhuma das opções, lança erro explicando o que configurar — nada de
/// connection string embutida no código.
///
/// ATENÇÃO: a connection string precisa ser do provider do contexto
/// escolhido. Para gerar migration do Postgres sem ter um Postgres rodando,
/// basta uma connection string com formato válido (ex.:
/// "Host=localhost;Database=parking;Username=parking;Password=x") — gerar
/// migration não conecta no banco; só aplicar (database update) conecta.
/// </summary>
public class SqlServerParkingDbContextFactory
    : IDesignTimeDbContextFactory<SqlServerParkingDbContext>
{
    public SqlServerParkingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SqlServerParkingDbContext>()
            .UseSqlServer(DesignTimeConnectionString.Resolve())
            .Options;

        return new SqlServerParkingDbContext(options);
    }
}

/// <summary>Factory de design-time do PostgreSQL (ver a do SQL Server).</summary>
public class PostgresParkingDbContextFactory
    : IDesignTimeDbContextFactory<PostgresParkingDbContext>
{
    public PostgresParkingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PostgresParkingDbContext>()
            .UseNpgsql(DesignTimeConnectionString.Resolve())
            .Options;

        return new PostgresParkingDbContext(options);
    }
}

internal static class DesignTimeConnectionString
{
    public static string Resolve() =>
        Environment.GetEnvironmentVariable("PARKING_CONNECTION_STRING")
        ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
        ?? ReadFromApiAppSettings()
        ?? throw new InvalidOperationException(
            "Connection string não encontrada para a migration. Configure " +
            "ConnectionStrings:DefaultConnection no appsettings.Development.json do Parking.Api " +
            "(copie do appsettings.Development.example.json) ou a variável de ambiente " +
            "ConnectionStrings__DefaultConnection.");

    private static string? ReadFromApiAppSettings()
    {
        foreach (var apiFolder in CandidateApiFolders())
        {
            foreach (var fileName in new[] { "appsettings.Development.json", "appsettings.json" })
            {
                var path = Path.Combine(apiFolder, fileName);
                if (!File.Exists(path))
                    continue;

                try
                {
                    using var document = JsonDocument.Parse(
                        File.ReadAllText(path),
                        new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });

                    if (document.RootElement.TryGetProperty("ConnectionStrings", out var section)
                        && section.TryGetProperty("DefaultConnection", out var value)
                        && value.GetString() is { Length: > 0 } connectionString)
                    {
                        return connectionString;
                    }
                }
                catch (JsonException)
                {
                    // appsettings inválido: tenta o próximo arquivo/fallback.
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateApiFolders()
    {
        // O dotnet-ef pode rodar a partir da raiz da solution, da pasta do
        // projeto Infrastructure ou da pasta de saída (bin). Procura o
        // Parking.Api subindo a árvore a partir do diretório atual e do
        // assembly, sem depender de um único ponto de partida.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var folder = new DirectoryInfo(start);
            while (folder is not null)
            {
                foreach (var relative in new[]
                         {
                             Path.Combine("src", "Parking.Api"),
                             "Parking.Api",
                             Path.Combine("..", "Parking.Api")
                         })
                {
                    var candidate = Path.GetFullPath(Path.Combine(folder.FullName, relative));
                    if (Directory.Exists(candidate) && seen.Add(candidate))
                        yield return candidate;
                }

                folder = folder.Parent;
            }
        }
    }
}
