using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

/// <summary>
/// FR-23 / M90: MailKit implementation of IEmailService.
/// Uses MimeMessage + MailKit SmtpClient (not System.Net.Mail).
/// M93 will call this from a Hangfire fire-and-forget job so delivery is non-blocking.
/// </summary>
public sealed class MailKitEmailService(
    IOptions<SmtpSettings> options,
    ILogger<MailKitEmailService> logger) : IEmailService
{
    public async Task SendEmailAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentNullException.ThrowIfNull(htmlBody);

        var settings = options.Value;
        var errors = settings.Validate();
        if (errors.Count > 0)
        {
            throw new InvalidOperationException("SMTP configuration is invalid: " + string.Join(" ", errors));
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        var secureSocketOptions = ResolveSecureSocketOptions(settings);

        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, secureSocketOptions, cancellationToken);

            if (!string.IsNullOrWhiteSpace(settings.Username))
            {
                await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
            }

            await client.SendAsync(message, cancellationToken);
            logger.LogInformation("Email sent to {Recipient} with subject {Subject}.", to, subject);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to send email to {Recipient} with subject {Subject}.", to, subject);
            throw;
        }
        finally
        {
            if (client.IsConnected)
            {
                await client.DisconnectAsync(quit: true, cancellationToken);
            }
        }
    }

    internal static SecureSocketOptions ResolveSecureSocketOptions(SmtpSettings settings)
    {
        // Port 465 is implicit TLS (SMTPS).
        // For all other ports, UseSsl=true requires mandatory STARTTLS (no silent downgrade).
        // Local test inboxes (Mailpit/smtp4dev) use UseSsl=false => None.
        if (settings.Port == 465)
            return SecureSocketOptions.SslOnConnect;

        return settings.UseSsl
            ? SecureSocketOptions.StartTls
            : SecureSocketOptions.None;
    }
}
