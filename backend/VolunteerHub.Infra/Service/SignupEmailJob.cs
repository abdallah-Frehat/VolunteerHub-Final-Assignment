using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service
{
    /// <summary>
    /// FR-23: emails about a volunteer's sign-ups. Everything is read again when the job runs, and a
    /// failed delivery is thrown so Hangfire tries again. The in-app notification never depends on it.
    /// </summary>
    public sealed class SignupEmailJob(
        AppDbContext db,
        IEmailService emailService,
        EmailContent content,
        ILogger<SignupEmailJob> logger)
    {
        public Task SendSignupReceivedAsync(int signupId) =>
            SendAboutSignupAsync(
                signupId,
                ShiftSignupStatuses.Pending,
                "We received your request for",
                "We received your request",
                "A coordinator will review it. We will email you the answer.");

        public Task SendSignupCancelledAsync(int signupId) =>
            SendAboutSignupAsync(
                signupId,
                ShiftSignupStatuses.Cancelled,
                "You cancelled your request for",
                "Your request was cancelled",
                "You cancelled this shift, so your place is free for somebody else.");

        private async Task SendAboutSignupAsync(int signupId, string status, string subject, string heading, string text)
        {
            var signup = await FindSignupAsync(signupId, status);
            if (signup is null) return;

            var @event = signup.Shift!.Event!;
            var body = $"<p>Hello {Name(signup.User)}. {text}</p>" + content.EventDetails(@event, [signup.Shift]);
            await SendAsync(signup.User, $"{subject} {@event.Title}", heading, body, @event.Id);
        }

        public async Task SendSignupApprovedAsync(int signupId)
        {
            var signup = await FindSignupAsync(signupId, ShiftSignupStatuses.Approved);
            if (signup is null) return;

            var @event = signup.Shift!.Event!;
            var body = $"<p>Good news, {Name(signup.User)}. Your request was approved, and we are expecting you.</p>" +
                content.EventDetails(@event, [signup.Shift]);
            if (@event.GroupLink is not null)
            {
                body += $"<p>Talk to the team before the day: <a href=\"{EmailContent.Encode(@event.GroupLink)}\">join the group</a>.</p>";
            }

            await SendAsync(signup.User, $"You are approved for {@event.Title}", "You are approved", body, @event.Id);
        }

        public async Task SendSignupRejectedAsync(int signupId)
        {
            var signup = await FindSignupAsync(signupId, ShiftSignupStatuses.Rejected);
            if (signup is null) return;

            var @event = signup.Shift!.Event!;
            var body = $"<p>Hello {Name(signup.User)}. Your request for this shift was not accepted.</p>" +
                content.EventDetails(@event, [signup.Shift]);
            if (!string.IsNullOrWhiteSpace(signup.DecisionReason))
            {
                body += $"<p>Reason: {EmailContent.Encode(signup.DecisionReason)}</p>";
            }

            await SendAsync(signup.User, $"Your request for {@event.Title} was not accepted", "Request not accepted", body, @event.Id);
        }

        public async Task SendEventCancelledAsync(int eventId, int userId)
        {
            var (user, @event) = await FindAsync(eventId, userId);
            if (@event is null) return;

            // The cancellation already closed the sign-ups, so list the shifts it closed.
            var shifts = await ShiftsAsync(eventId, userId, ShiftSignupStatuses.Cancelled);
            var body = $"<p>Hello {Name(user)}. This event was cancelled, so you do not need to come.</p>" +
                content.EventDetails(@event, shifts);

            await SendAsync(user, $"Cancelled: {@event.Title}", "This event was cancelled", body, eventId);
        }

        public async Task SendEventChangedAsync(int eventId, int userId, string changes)
        {
            var (user, @event) = await FindAsync(eventId, userId);
            if (@event is null) return;

            var shifts = await ShiftsAsync(
                eventId, userId, ShiftSignupStatuses.Pending, ShiftSignupStatuses.Approved);
            if (shifts.Count == 0) return;

            var body = $"<p>Hello {Name(user)}. An event you signed up for was updated. " +
                $"Changed: {EmailContent.Encode(changes)}.</p><p>These are the details now:</p>" +
                content.EventDetails(@event, shifts);

            await SendAsync(user, $"Updated: {@event.Title}", "This event was updated", body, eventId);
        }

        private async Task<ShiftSignup?> FindSignupAsync(int signupId, string expectedStatus)
        {
            var signup = await db.ShiftSignups
                .AsNoTracking()
                .Include(s => s.User)
                .Include(s => s.Shift)
                    .ThenInclude(shift => shift!.Event)
                .FirstOrDefaultAsync(s => s.Id == signupId);

            if (signup?.Shift?.Event is not null && signup.Status == expectedStatus) return signup;

            logger.LogInformation("Skipped email: sign-up {SignupId} is no longer {Status}.", signupId, expectedStatus);
            return null;
        }

        private async Task<(User? User, Event? Event)> FindAsync(int eventId, int userId) =>
            (await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId),
             await db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventId));

        private Task<List<Shift>> ShiftsAsync(int eventId, int userId, params string[] statuses) =>
            db.ShiftSignups
                .AsNoTracking()
                .Where(s => s.UserId == userId && s.Shift!.EventId == eventId && statuses.Contains(s.Status))
                .Select(s => s.Shift!)
                .ToListAsync();

        private static string Name(User? user) => EmailContent.Encode(user?.FullName);

        private async Task SendAsync(User? user, string subject, string heading, string body, int eventId)
        {
            // An address nobody confirmed can belong to a stranger.
            if (user?.EmailVerifiedAt is null)
            {
                logger.LogWarning("Skipped email about event {EventId}: user {UserId} has no verified address.", eventId, user?.Id);
                return;
            }

            if (DemoAccounts.Owns(user.Email))
            {
                logger.LogInformation("Skipped email about event {EventId}: user {UserId} is a demo account.", eventId, user.Id);
                return;
            }

            await emailService.SendEmailAsync(
                user.Email,
                subject,
                EmailContent.Page(heading, body, "View event", content.Link($"/events/{eventId}")));
        }
    }
}
