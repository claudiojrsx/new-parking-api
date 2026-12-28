namespace Parking.Application.Interfaces;

/// <summary>
/// Envio de e-mails transacionais. A implementação (Infrastructure) usa SMTP
/// quando configurado; em Development sem SMTP, imprime o link no console da
/// API para testar o fluxo sem serviço de e-mail.
/// </summary>
public interface IEmailSender
{
    /// <summary>Envia o link de redefinição de senha (válido por 1 hora).</summary>
    Task SendPasswordResetAsync(string toEmail, string toName, string resetLink,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Avisa o dono da decisão da administração sobre o local dele
    /// (aprovado, recusado com motivo ou suspenso). Sem SMTP, não quebra
    /// nada: em Development o aviso sai no console; fora, só log de
    /// configuração ausente, sem conteúdo sensível.
    /// </summary>
    Task SendPlaceReviewDecisionAsync(string toEmail, string toName, string placeName,
        string decision, string? reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Avisa o solicitante da decisão da administração sobre o acesso de
    /// dono dele (aprovado, ou recusado com motivo). Mesmo comportamento
    /// do aviso de local: sem SMTP, em Development sai no console e fora
    /// só loga a ausência; falha de envio não desfaz a decisão.
    /// </summary>
    Task SendOwnerRequestDecisionAsync(string toEmail, string toName,
        string establishmentName, string decision, string? reason,
        CancellationToken cancellationToken = default);
}

/// <summary>Seção "App" do appsettings.</summary>
public class AppOptions
{
    public const string SectionName = "App";

    /// <summary>
    /// URL pública do front, usada para montar o link do e-mail
    /// ({FrontendUrl}/redefinir-senha?token=...). Em dev, o Angular local;
    /// em produção, o domínio real (sem barra no final).
    /// </summary>
    public string FrontendUrl { get; set; } = "http://localhost:4200";
}

/// <summary>
/// Seção "Email" do appsettings (SMTP). Sem <see cref="Host"/> preenchido,
/// nenhum e-mail é tentado: em Development o link vai para o console da API;
/// fora de Development, só um aviso de configuração ausente é registrado.
/// A senha SMTP vai só no appsettings.Development.json local (fora do Git)
/// ou em variável de ambiente (Email__Password) — nunca no código.
/// </summary>
public class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    /// <summary>Remetente; se vazio, usa o <see cref="Username"/>.</summary>
    public string From { get; set; } = string.Empty;

    public string FromName { get; set; } = "Maré";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) &&
        (!string.IsNullOrWhiteSpace(From) || !string.IsNullOrWhiteSpace(Username));
}
