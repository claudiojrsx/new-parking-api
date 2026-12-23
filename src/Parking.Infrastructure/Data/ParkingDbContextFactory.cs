using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Parking.Infrastructure.Data;

/// <summary>
/// Permite gerar/aplicar migrations com o dotnet-ef sem subir a API.
///
/// A connection string é resolvida nesta ordem, para a migration ir para o
/// mesmo banco que a API usa (inclusive se você trocar o Docker pelo LocalDB
/// ou por um SQL Server seu no appsettings.Development.json):
/// 1. Variável de ambiente PARKING_CONNECTION_STRING
/// 2. Variável de ambiente ConnectionStrings__DefaultConnection
/// 3. ConnectionStrings:DefaultConnection do appsettings.Development.json
///    (e depois do appsettings.json) do projeto Parking.Api
/// Sem nenhuma das opções, lança erro explicando o que configurar — nada de
/// connection string embutida no código.
/// </summary>
public class ParkingDbContextFactory : IDesignTimeDbContextFactory<ParkingDbContext>
{
    public ParkingDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("PARKING_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? ReadFromApiAppSettings()
            ?? throw new InvalidOperationException(
                "Connection string não encontrada para a migration. Configure " +
                "ConnectionStrings:DefaultConnection no appsettings.Development.json do Parking.Api " +
                "(copie do appsettings.Development.example.json) ou a variável de ambiente " +
                "ConnectionStrings__DefaultConnection.");

        var options = new DbContextOptionsBuilder<ParkingDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new ParkingDbContext(options);
    }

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
