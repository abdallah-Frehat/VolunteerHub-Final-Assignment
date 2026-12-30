using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service;

public sealed class ShiftReminderJob(
    AppDbContext db,
    INotificationRepository notificationRepository,
    ILogger<ShiftReminderJob> logger)
{
    public async Task SendReminderAsync(int signupId)
    {
        var signup = await db.ShiftSignups
            .AsNoTracking()
            .Include(s => s.Shift)
                .ThenInclude(sh => sh!.Event)
            .FirstOrDefaultAsync(s => s.Id == signupId);

        if (signup?.Shift is null)
        {
            logger.LogWarning("Reminder skipped: signup {SignupId} not found.", signupId);
            return;
        }

        
        if (!string.Equals(signup.Status, ShiftSignupStatuses.Approved,
                StringComparison.OrdinalIgnoreCase))
        {
            logger.LogInformation(
                "Reminder skipped: signup {SignupId} is {Status}.", signupId, signup.Status);
            return;
        }

        var shift = signup.Shift;
        if (shift.StartTime <= DateTime.UtcNow)
        {
            return;
        }

        var eventTitle = shift.Event?.Title ?? $"Event {shift.EventId}";
        var when = shift.StartTime.ToString("yyyy-MM-dd HH:mm");

        var notification = new Notification
        {
            UserId = signup.UserId,
            Title = "Shift reminder",
            Message = $"Reminder: \"{shift.Title}\" in \"{eventTitle}\" starts on {when} UTC.",
            Link = $"/events/{shift.EventId}",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        };

        await notificationRepository.AddRangeAsync([notification]);
    }
}