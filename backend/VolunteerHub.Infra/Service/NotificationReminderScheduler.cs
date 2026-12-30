using Hangfire;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

public sealed class NotificationReminderScheduler(
    IBackgroundJobClient backgroundJobClient) : IReminderScheduler
{
    public Task ScheduleShiftReminderAsync(
        ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default)
    {
        var runAtUtc = DateTime.SpecifyKind(shift.StartTime, DateTimeKind.Utc).AddHours(-24);

        // The 24h mark already passed: no reminder.
        if (runAtUtc <= DateTime.UtcNow)
        {
            return Task.CompletedTask;
        }

        backgroundJobClient.Schedule<ShiftReminderJob>(
            job => job.SendReminderAsync(signup.Id),
            new DateTimeOffset(runAtUtc));

        return Task.CompletedTask;
    }
}