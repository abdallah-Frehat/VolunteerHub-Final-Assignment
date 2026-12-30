using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

/// <summary>
/// Sends the code while the person waits for it, not as a background job, so the page can say
/// when no email went out.
/// </summary>
public sealed class VerificationEmailSender(
    IUserRepositry users,
    IPasswordHasher hasher,
    IEmailService emailService,
    ILogger<VerificationEmailSender> logger)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(20);

    public async Task<bool> SendAsync(User user)
    {
        // A new account cannot confirm an address of the demo domain, and the page says no code was sent.
        if (DemoAccounts.Owns(user.Email)) return false;

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        user.EmailVerificationCodeHash = hasher.Hash(code);
        user.EmailVerificationExpiresAt = DateTime.UtcNow + CodeLifetime;
        user.EmailVerificationAttempts = 0;
        user.EmailVerificationSentAt = DateTime.UtcNow;
        await users.UpdateAsync(user);

        var body = $"<p>Hello {EmailContent.Encode(user.FullName)}. Enter this code on the page where you signed up:</p>" +
            $"<p style=\"margin:20px 0;font-size:32px;font-weight:bold;letter-spacing:8px\">{code}</p>";
        try
        {
            using var timeout = new CancellationTokenSource(SendTimeout);
            await emailService.SendEmailAsync(
                user.Email,
                "Your VolunteerHub verification code",
                EmailContent.Page(
                    "Confirm your email address",
                    body,
                    footer: $"The code works for {CodeLifetime.TotalMinutes:0} minutes. If you did not create this account, ignore this email."),
                timeout.Token);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The verification code for user {UserId} was not sent. Check the Smtp settings.", user.Id);
            // Nothing arrived, so another try does not have to wait.
            user.EmailVerificationSentAt = null;
            await users.UpdateAsync(user);
            return false;
        }
    }
}
