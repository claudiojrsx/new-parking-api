namespace Parking.Infrastructure.Security;

/// <summary>Configuração do JWT, lida da seção "Jwt" do appsettings.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>Chave de assinatura. Mínimo 32 caracteres. Em produção, via variável de ambiente/secret.</summary>
    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "Parking.Api";
    public string Audience { get; set; } = "Parking.Client";
    public int ExpirationHours { get; set; } = 12;
}
