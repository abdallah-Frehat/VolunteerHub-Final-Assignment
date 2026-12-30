namespace VolunteerHub.Core.Service;

/// <summary>
/// FR-23 / M89: email delivery contract. Core must not depend on MailKit or SMTP infrastructure.
/// </summary>
public interface IEmailService
{
    Task SendEmailAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default);
}
