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

    private MailMessage BuildMessage(string toEmail, string toName, string resetLink)
    {
        var from = string.IsNullOrWhiteSpace(options.From) ? options.Username : options.From;
        var message = new MailMessage
        {
            From = new MailAddress(from, options.FromName),
            Subject = "Redefina sua senha do Parking",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8
        };
        message.To.Add(new MailAddress(toEmail, toName));

        var text = $"""
            Olá, {toName}!

            Recebemos um pedido para redefinir a senha da sua conta no Parking.
            Para criar uma nova senha, abra o link abaixo (válido por 1 hora e
            de uso único):

            {resetLink}

            Se não foi você que pediu, ignore este e-mail: sua senha continua a
            mesma e o link expira sozinho.

            Equipe Parking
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
                  Parking<span style="color:#c6a56b;">.</span>
                </p>
                <h1 style="margin:0 0 12px;font-size:20px;color:#13283a;">Redefina sua senha</h1>
                <p style="margin:0 0 12px;line-height:1.55;">Olá, {safeName}!</p>
                <p style="margin:0 0 20px;line-height:1.55;">
                  Recebemos um pedido para redefinir a senha da sua conta no Parking.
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
