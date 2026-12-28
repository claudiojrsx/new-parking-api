using Microsoft.Extensions.Configuration;

namespace Parking.Infrastructure.Data;

/// <summary>
/// Provider de banco de dados suportado pelo Parking.
///
/// - <see cref="SqlServer"/>: padrão (desenvolvimento local do Claudio e
///   deploy em VPS paga). É o comportamento de sempre: sem configurar nada,
///   a API usa SQL Server.
/// - <see cref="Postgres"/>: variante gratuita (Oracle Cloud Always Free,
///   VM ARM — a imagem do SQL Server não roda em ARM). Ver a seção
///   "Deploy gratuito na Oracle Cloud" do README do pacote parking-deploy.
///
/// A escolha vem de <c>Database:Provider</c> no appsettings ou da variável
/// de ambiente <c>Database__Provider</c>. A connection string continua em
/// <c>ConnectionStrings:DefaultConnection</c> nos dois casos — só muda o
/// formato dela (o de cada banco).
/// </summary>
public enum DatabaseProvider
{
    SqlServer,
    Postgres
}

public static class DatabaseProviderExtensions
{
    /// <summary>Nome amigável para logs e mensagens.</summary>
    public static string DisplayName(this DatabaseProvider provider) => provider switch
    {
        DatabaseProvider.SqlServer => "SQL Server",
        DatabaseProvider.Postgres => "PostgreSQL",
        _ => provider.ToString()
    };

    /// <summary>
    /// Lê <c>Database:Provider</c> da configuração. Ausente/vazio = SQL
    /// Server (padrão histórico). Valor desconhecido falha na subida com
    /// mensagem clara — nunca cai silenciosamente para outro banco.
    /// </summary>
    public static DatabaseProvider ReadFromConfiguration(IConfiguration configuration) =>
        Parse(configuration["Database:Provider"]);

    public static DatabaseProvider Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return DatabaseProvider.SqlServer;

        return value.Trim().ToLowerInvariant() switch
        {
            "sqlserver" or "sql-server" or "mssql" => DatabaseProvider.SqlServer,
            "postgres" or "postgresql" or "npgsql" => DatabaseProvider.Postgres,
            _ => throw new InvalidOperationException(
                $"Database:Provider inválido: \"{value}\". Valores aceitos: " +
                "\"SqlServer\" (padrão) ou \"Postgres\". Confira o appsettings ou a " +
                "variável de ambiente Database__Provider.")
        };
    }
}
