using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;
using NexVoce.Domain.Contracts;

namespace NexVoce.Infrastructure.Services;

public interface IEmailSenderService
{
    Task<EmailOperationResult> TestConnectionAsync(EmailSettings settings, CancellationToken ct = default);
    Task<EmailOperationResult> SendInvoiceEmailAsync(InvoiceEmailRequest request, CancellationToken ct = default);
}

public class SmtpEmailSenderService(
    ISystemSettingsService settingsService,
    ILogger<SmtpEmailSenderService> logger) : IEmailSenderService
{
    public async Task<EmailOperationResult> TestConnectionAsync(EmailSettings settings, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.SmtpHost))
            return new EmailOperationResult(false, "Inserisci l'host SMTP.");
        if (settings.SmtpPort is <= 0 or > 65535)
            return new EmailOperationResult(false, "Porta SMTP non valida.");

        try
        {
            using var client = new SmtpClient { Timeout = 15000 };
            var socketOption = MapSecurity(settings.SecurityMode);
            await client.ConnectAsync(settings.SmtpHost.Trim(), settings.SmtpPort, socketOption, ct);

            if (!string.IsNullOrWhiteSpace(settings.SmtpUsername))
            {
                await client.AuthenticateAsync(settings.SmtpUsername.Trim(), settings.SmtpPassword ?? string.Empty, ct);
            }

            await client.DisconnectAsync(true, ct);
            return new EmailOperationResult(true, $"Connessione SMTP riuscita ({settings.SmtpHost}:{settings.SmtpPort}).");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMTP connection test failed for {Host}:{Port}", settings.SmtpHost, settings.SmtpPort);
            return new EmailOperationResult(false, $"Errore SMTP: {ex.Message}");
        }
    }

    public async Task<EmailOperationResult> SendInvoiceEmailAsync(InvoiceEmailRequest request, CancellationToken ct = default)
    {
        var settings = await settingsService.GetEmailSettingsAsync(ct);
        if (!settings.Enabled)
            return new EmailOperationResult(false, "L'invio email è disabilitato nelle Impostazioni.");
        if (string.IsNullOrWhiteSpace(settings.SmtpHost))
            return new EmailOperationResult(false, "Host SMTP non configurato nelle Impostazioni.");
        if (string.IsNullOrWhiteSpace(settings.FromEmail))
            return new EmailOperationResult(false, "Email mittente non configurata nelle Impostazioni.");
        if (string.IsNullOrWhiteSpace(request.ToEmail))
            return new EmailOperationResult(false, "Inserisci almeno un indirizzo email destinatario.");

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(
                string.IsNullOrWhiteSpace(settings.FromName) ? settings.FromEmail.Trim() : settings.FromName.Trim(),
                settings.FromEmail.Trim()));

            foreach (var addr in SplitAddresses(request.ToEmail))
                message.To.Add(MailboxAddress.Parse(addr));

            if (!string.IsNullOrWhiteSpace(request.CcEmails))
            {
                foreach (var cc in SplitAddresses(request.CcEmails))
                    message.Cc.Add(MailboxAddress.Parse(cc));
            }

            message.Subject = request.Subject?.Trim() ?? string.Empty;

            var builder = new BodyBuilder
            {
                TextBody = request.Body ?? string.Empty
            };

            foreach (var att in request.Attachments)
            {
                builder.Attachments.Add(att.FileName, att.Content, ContentType.Parse(att.ContentType));
            }

            message.Body = builder.ToMessageBody();

            using var client = new SmtpClient { Timeout = 30000 };
            var socketOption = MapSecurity(settings.SecurityMode);
            await client.ConnectAsync(settings.SmtpHost.Trim(), settings.SmtpPort, socketOption, ct);

            if (!string.IsNullOrWhiteSpace(settings.SmtpUsername))
            {
                await client.AuthenticateAsync(settings.SmtpUsername.Trim(), settings.SmtpPassword ?? string.Empty, ct);
            }

            await client.SendAsync(new MailKit.SendRequest(message), ct);
            await client.DisconnectAsync(true, ct);

            return new EmailOperationResult(true, $"Email inviata con successo a {request.ToEmail}.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send invoice email to {To}", request.ToEmail);
            return new EmailOperationResult(false, $"Errore invio email: {ex.Message}");
        }
    }

    private static SecureSocketOptions MapSecurity(SmtpSecurityMode mode) => mode switch
    {
        SmtpSecurityMode.StartTls => SecureSocketOptions.StartTls,
        SmtpSecurityMode.SslOnConnect => SecureSocketOptions.SslOnConnect,
        SmtpSecurityMode.None => SecureSocketOptions.None,
        _ => SecureSocketOptions.Auto
    };

    private static IEnumerable<string> SplitAddresses(string raw) =>
        raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s));
}
