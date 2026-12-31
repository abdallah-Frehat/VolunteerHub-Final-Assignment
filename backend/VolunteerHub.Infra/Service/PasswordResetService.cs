using FluentValidation;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service;

public sealed class PasswordResetService(
    AppDbContext db,
    IPasswordHasher hasher,
    IEmailService emailService,
    EmailContent content,
    IBackgroundJobClient jobs,
    IValidator<ForgotPasswordRequestDto> forgotValidator,
    IValidator<ResetPasswordRequestDto> resetValidator) : IPasswordResetService
{
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);

    
    public async Task RequestAsync(ForgotPasswordRequestDto dto)
    {
        await forgotValidator.ValidateAndThrowAsync(dto);

        var email = dto.Email.Trim().ToLower();
        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.IsActive);

        if (user is null || DemoAccounts.Owns(user.Email)) return;

        jobs.Enqueue<IPasswordResetService>(service => service.SendLinkAsync(user.Id));
    }

    public async Task SendLinkAsync(int userId)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (user is null) return;

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        user.PasswordResetTokenHash = HashToken(token);
        user.PasswordResetExpiresAt = DateTime.UtcNow + LinkLifetime;
        await db.SaveChangesAsync();

        await emailService.SendEmailAsync(
            user.Email,
            "Reset your VolunteerHub password",
            EmailContent.Page(
                "Reset your password",
                $"<p>Hello {EmailContent.Encode(user.FullName)}. Use this button to choose a new password.</p>",
                "Choose a new password",
                content.Link($"/auth/reset-password?token={token}"),
                $"The link works once and expires after {LinkLifetime.TotalMinutes:0} minutes. If you did not ask for it, ignore this email."));
    }

    public async Task ResetAsync(ResetPasswordRequestDto dto)
    {
        await resetValidator.ValidateAndThrowAsync(dto);

        var tokenHash = HashToken(dto.Token);
        var passwordHash = hasher.Hash(dto.Password);
        var now = DateTime.UtcNow;

        var updated = await db.Users
            .Where(u => u.PasswordResetTokenHash == tokenHash && u.PasswordResetExpiresAt > now && u.IsActive)
            .ExecuteUpdateAsync(set => set
                .SetProperty(u => u.PasswordHash, passwordHash)
                .SetProperty(u => u.PasswordResetTokenHash, (string?)null)
                .SetProperty(u => u.PasswordResetExpiresAt, (DateTime?)null)
                // Opening the link proves that the address belongs to this person.
                .SetProperty(u => u.EmailVerifiedAt, u => u.EmailVerifiedAt ?? now));

        if (updated == 0)
            throw new BadRequestException("This reset link is invalid or has expired. Request a new one.");
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}