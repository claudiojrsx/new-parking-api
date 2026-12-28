using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Logging;
using Parking.Application.Interfaces;

namespace Parking.Infrastructure.Email;

/// <summary>
/// Envio de e-mail via SMTP (System.Net.Mail, sem pacote extra), configurado
/// pela seção "Email" do appsettings.
///
/// Sem SMTP configurado:
/// - em Development, o link de redefinição é impresso no console da API com
///   destaque, para testar o fluxo inteiro sem serviço de e-mail;
/// - fora de Development, o link NUNCA vai para log — só um aviso de que o
///   SMTP não está configurado (o pedido continua respondendo o 200 genérico).
///
/// Falha de envio também não vaza para quem pediu: é registrada em log (sem o
/// link) e a resposta do forgot-password segue a mesma mensagem genérica.
/// </summary>
public class SmtpEmailSender(EmailOptions options, bool isDevelopment,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendPasswordResetAsync(string toEmail, string toName, string resetLink,
        CancellationToken cancellationToken = default)
    {
        if (!options.IsConfigured)
        {
            if (isDevelopment)
            {
                Console.WriteLine();
                Console.WriteLine("============================================================");
                Console.WriteLine("  RECUPERAÇÃO DE SENHA (Development, sem SMTP configurado)");
                Console.WriteLine($"  Para: {toName} <{toEmail}>");
                Console.WriteLine("  Link de redefinição (válido por 1 hora, uso único):");
                Console.WriteLine($"  {resetLink}");
                Console.WriteLine("============================================================");
                Console.WriteLine();
            }
            else
            {
                logger.LogWarning(
                    "Pedido de recuperação de senha recebido, mas o SMTP não está configurado " +
                    "(seção Email do appsettings). Nenhum e-mail foi enviado.");
            }

            return;
        }

        try
        {
            using var message = BuildMessage(toEmail, toName, resetLink);
            using var client = new SmtpClient(options.Host, options.Port)
            {
                EnableSsl = options.UseSsl,
                Timeout = 15_000
            };

            if (!string.IsNullOrWhiteSpace(options.Username))
            {
                client.Credentials = new NetworkCredential(options.Username, options.Password);
            }

            await client.SendMailAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Sem o link nem a senha no log. Quem pediu vê a mensagem genérica
            // de sempre e pode pedir de novo (respeitado o limite de pedidos).
            logger.LogError(exception,
                "Falha ao enviar e-mail de recuperação de senha via SMTP ({Host}:{Port}).",
                options.Host, options.Port);
        }
    }

    public async Task SendPlaceReviewDecisionAsync(string toEmail, string toName,
        string placeName, string decision, string? reason,
        CancellationToken cancellationToken = default)
    {
        var (subject, headline, body) = decision switch
        {
            "approved" => ("Seu local foi aprovado no Maré", "Local aprovado!",
                $"O local \"{placeName}\" foi aprovado e já está no ar na Maré, " +
                "com o selo de local verificado."),
            "rejected" => ("Seu local precisa de ajustes no Maré", "Local não aprovado ainda",
                $"O local \"{placeName}\" ainda não foi aprovado." +
                (string.IsNullOrWhiteSpace(reason) ? "" : $" Motivo: {reason}") +
                " Corrija no painel e reenvie para análise."),
            _ => ("Seu local foi suspenso no Maré", "Local suspenso",
                $"O local \"{placeName}\" foi suspenso pela administração e saiu do ar." +
                (string.IsNullOrWhiteSpace(reason) ? "" : $" Motivo: {reason}")),
        };

        await SendDecisionAsync(toEmail, toName, subject, headline, body,
            "DECISÃO SOBRE LOCAL", "Decisão sobre local registrada",
            "e-mail de decisão sobre local", cancellationToken);
    }

    public async Task SendOwnerRequestDecisionAsync(string toEmail, string toName,
        string establishmentName, string decision, string? reason,
        CancellationToken cancellationToken = default)
    {
        var (subject, headline, body) = decision switch
        {
            "approved" => ("Sua conta de dono foi aprovada no Maré",
                "Conta de dono aprovada!",
                $"Sua solicitação de acesso de dono para \"{establishmentName}\" " +
                "foi aprovada. Você já pode cadastrar seus locais na Maré."),
            _ => ("Sua solicitação de dono precisa de ajustes no Maré",
                "Solicitação de dono não aprovada ainda",
                $"Sua solicitação de acesso de dono para \"{establishmentName}\" " +
                "ainda não foi aprovada." +
                (string.IsNullOrWhiteSpace(reason) ? "" : $" Motivo: {reason}") +
                " Você pode enviar uma nova solicitação na área da conta."),
        };

        await SendDecisionAsync(toEmail, toName, subject, headline, body,
            "DECISÃO SOBRE SOLICITAÇÃO DE DONO",
            "Decisão sobre solicitação de dono registrada",
            "e-mail de decisão sobre solicitação de dono", cancellationToken);
    }

    /// <summary>
    /// Envio comum dos avisos de decisão (local e solicitação de dono):
    /// texto + HTML no tema Maré, com escape. Sem SMTP: Development
    /// imprime no console, produção só loga a ausência. Falha de envio é
    /// registrada e não desfaz a decisão já gravada.
    /// </summary>
    private async Task SendDecisionAsync(string toEmail, string toName,
        string subject, string headline, string body, string consoleTitle,
        string logSubject, string logEmailKind,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            if (isDevelopment)
            {
                Console.WriteLine();
                Console.WriteLine("============================================================");
                Console.WriteLine($"  {consoleTitle} (Development, sem SMTP configurado)");
                Console.WriteLine($"  Para: {toName} <{toEmail}>");
                Console.WriteLine($"  {headline} {body}");
                Console.WriteLine("============================================================");
                Console.WriteLine();
            }
            else
            {
                logger.LogWarning(
                    "{LogSubject}, mas o SMTP não está configurado " +
                    "(seção Email do appsettings). Nenhum e-mail foi enviado.",
                    logSubject);
            }
            return;
        }

        try
        {
            var from = string.IsNullOrWhiteSpace(options.From) ? options.Username : options.From;
            using var message = new MailMessage
            {
                From = new MailAddress(from, options.FromName),
                Subject = subject,
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8,
                Body = $"Olá, {toName}!\n\n{body}\n\nEquipe Maré\n",
                IsBodyHtml = false,
            };
            message.To.Add(new MailAddress(toEmail, toName));
            var safeName = WebUtility.HtmlEncode(toName);
            var safeHeadline = WebUtility.HtmlEncode(headline);
            var safeBody = WebUtility.HtmlEncode(body);
            var html = $"""
                <!DOCTYPE html>
                <html lang="pt-BR">
                <body style="margin:0;padding:24px;background:#f4f5f6;font-family:Arial,Helvetica,sans-serif;color:#1f2a33;">
                  <div style="max-width:520px;margin:0 auto;background:#ffffff;border:1px solid #e3e7eb;border-top:3px solid #c6a56b;border-radius:14px;padding:32px 28px;">
                    <p style="margin:0 0 20px;font-size:20px;font-weight:bold;color:#13283a;">
                      Maré<span style="color:#c6a56b;">.</span>
                    </p>
                    <h1 style="margin:0 0 12px;font-size:20px;color:#13283a;">{safeHeadline}</h1>
                    <p style="margin:0 0 12px;line-height:1.55;">Olá, {safeName}!</p>
                    <p style="margin:0;line-height:1.55;">{safeBody}</p>
                  </div>
                </body>
                </html>
                """;
            message.AlternateViews.Add(
                AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, "text/html"));

            using var client = new SmtpClient(options.Host, options.Port)
            {
                EnableSsl = options.UseSsl,
                Timeout = 15_000
            };
            if (!string.IsNullOrWhiteSpace(options.Username))
                client.Credentials = new NetworkCredential(options.Username, options.Password);
            await client.SendMailAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Decisão já gravada; falha de e-mail não desfaz nem vaza detalhe.
            logger.LogError(exception,
                "Falha ao enviar {LogEmailKind} via SMTP ({Host}:{Port}).",
                logEmailKind, options.Host, options.Port);
        }
    }

    private MailMessage BuildMessage(string toEmail, string toName, string resetLink)
    {
        var from = string.IsNullOrWhiteSpace(options.From) ? options.Username : options.From;
        var message = new MailMessage
        {
            From = new MailAddress(from, options.FromName),
            Subject = "Redefina sua senha do Maré",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8
        };
        message.To.Add(new MailAddress(toEmail, toName));

        var text = $"""
            Olá, {toName}!

            Recebemos um pedido para redefinir a senha da sua conta no Maré.
            Para criar uma nova senha, abra o link abaixo (válido por 1 hora e
            de uso único):

            {resetLink}

            Se não foi você que pediu, ignore este e-mail: sua senha continua a
            mesma e o link expira sozinho.

            Equipe Maré
            """;
        message.Body = text;
        message.IsBodyHtml = false;

        var safeName = WebUtility.HtmlEncode(toName);
        var safeLink = WebUtility.HtmlEncode(resetLink);
        var html = $"""
            <!DOCTYPE html>
            <html lang="pt-BR">
            <body style="margin:0;padding:24px;background:#f4f5f6;font-family:Arial,Helvetica,sans-serif;color:#1f2a33;">
              <div style="max-width:520px;margin:0 auto;background:#ffffff;border:1px solid #e3e7eb;border-top:3px solid #c6a56b;border-radius:14px;padding:32px 28px;">
                <p style="margin:0 0 20px;font-size:20px;font-weight:bold;color:#13283a;">
                  Maré<span style="color:#c6a56b;">.</span>
                </p>
                <h1 style="margin:0 0 12px;font-size:20px;color:#13283a;">Redefina sua senha</h1>
                <p style="margin:0 0 12px;line-height:1.55;">Olá, {safeName}!</p>
                <p style="margin:0 0 20px;line-height:1.55;">
                  Recebemos um pedido para redefinir a senha da sua conta no Maré.
                  Clique no botão abaixo para criar uma nova senha. O link é válido
                  por <strong>1 hora</strong> e só pode ser usado uma vez.
                </p>
                <p style="margin:0 0 20px;">
                  <a href="{safeLink}"
                     style="display:inline-block;background:#24506b;color:#ffffff;text-decoration:none;font-weight:bold;padding:12px 22px;border-radius:9px;">
                    Redefinir minha senha
                  </a>
                </p>
                <p style="margin:0 0 12px;line-height:1.55;font-size:13px;color:#5f6d78;">
                  Se o botão não funcionar, copie e cole este endereço no navegador:<br />
                  <a href="{safeLink}" style="color:#24506b;word-break:break-all;">{safeLink}</a>
                </p>
                <p style="margin:0;line-height:1.55;font-size:13px;color:#5f6d78;">
                  Se não foi você que pediu, ignore este e-mail: sua senha continua
                  a mesma e o link expira sozinho.
                </p>
              </div>
            </body>
            </html>
            """;
        message.AlternateViews.Add(
            AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, "text/html"));

        return message;
    }
}
