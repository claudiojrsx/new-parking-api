namespace Parking.Application.Interfaces;

/// <summary>
/// Seção "Admin" do appsettings: e-mails que administram a Maré
/// (painel /admin, endpoints /admin-api). Definido só no servidor —
/// appsettings.Development.json local ou variáveis de ambiente
/// Admin__Emails__0, Admin__Emails__1... em produção. Ninguém vira
/// administrador se cadastrando; lista vazia = ninguém é admin.
/// </summary>
public class AdminOptions
{
    public const string SectionName = "Admin";

    public List<string> Emails { get; set; } = [];

    public bool IsAdmin(string? email) =>
        !string.IsNullOrWhiteSpace(email) &&
        Emails.Any(e => string.Equals(e?.Trim(), email.Trim(),
            StringComparison.OrdinalIgnoreCase));
}
