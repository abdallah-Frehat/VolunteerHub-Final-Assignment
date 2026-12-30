using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Tests;

public sealed class NotificationAndReminderContractTests
{
    private sealed class RecordingNotificationDouble : INotificationDispatcher, IReminderScheduler
    {
        public List<string> Calls { get; } = [];

        public Task DispatchNewSignupAsync(
            ShiftSignup signup,
            Shift shift,
            CancellationToken cancellationToken = default)
        {
            Calls.Add($"new signup:{signup.UserId}:{shift.Id}");
            return Task.CompletedTask;
        }

        public Task DispatchSignupApprovedAsync(
            ShiftSignup signup,
            Shift shift,
            CancellationToken cancellationToken = default)
        {
            Calls.Add($"approved:{signup.UserId}:{shift.Id}");
            return Task.CompletedTask;
        }

        public Task DispatchSignupRejectedAsync(
            ShiftSignup signup,
            Shift shift,
            string? reason = null,
            CancellationToken cancellationToken = default)
        {
            Calls.Add($"rejected:{signup.UserId}:{shift.Id}:{reason}");
            return Task.CompletedTask;
        }

        public Task DispatchSignupCancelledAsync(ShiftSignup signup, CancellationToken cancellationToken = default)
        {
            Calls.Add($"signup cancelled:{signup.Id}");
            return Task.CompletedTask;
        }

        public Task DispatchEventCancelledAsync(
            Event @event,
            IReadOnlyCollection<int> affectedVolunteerIds,
            CancellationToken cancellationToken = default)
        {
            Calls.Add($"event cancelled:{@event.Id}:{string.Join(",", affectedVolunteerIds.OrderBy(x => x))}");
            return Task.CompletedTask;
        }

        public Task DispatchEventChangedAsync(
            Event @event,
            string changes,
            int? shiftId = null,
            CancellationToken cancellationToken = default)
        {
            Calls.Add($"event changed:{@event.Id}:{shiftId}:{changes}");
            return Task.CompletedTask;
        }

        public Task ScheduleShiftReminderAsync(
            ShiftSignup signup,
            Shift shift,
            CancellationToken cancellationToken = default)
        {
            Calls.Add($"reminder:{signup.UserId}:{shift.Id}");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task RecordingDouble_CapturesAllLifecycleAndReminderCalls()
    {
        var recorder = new RecordingNotificationDouble();
        var @event = new Event { Id = 10, Title = "Cleanup" };
        var shift = new Shift { Id = 20, EventId = 10, Title = "Morning" };
        var signup = new ShiftSignup { Id = 30, ShiftId = 20, UserId = 5 };

        await recorder.DispatchNewSignupAsync(signup, shift);
        await recorder.DispatchSignupApprovedAsync(signup, shift);
        await recorder.ScheduleShiftReminderAsync(signup, shift);
        await recorder.DispatchSignupRejectedAsync(signup, shift, "No space");
        await recorder.DispatchEventCancelledAsync(@event, [5, 9]);

        Assert.Equal(
            [
                "new signup:5:20",
                "approved:5:20",
                "reminder:5:20",
                "rejected:5:20:No space",
                "event cancelled:10:5,9"
            ],
            recorder.Calls);
    }
}