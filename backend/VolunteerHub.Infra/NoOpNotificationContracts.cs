using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service
{
    public sealed class NoOpNotificationDispatcher : INotificationDispatcher
    {
        public Task DispatchNewSignupAsync(
            ShiftSignup signup,
            Shift shift,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DispatchSignupApprovedAsync(
            ShiftSignup signup,
            Shift shift,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DispatchSignupRejectedAsync(
            ShiftSignup signup,
            Shift shift,
            string? reason = null,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DispatchSignupCancelledAsync(
            ShiftSignup signup,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DispatchEventCancelledAsync(
            Event @event,
            IReadOnlyCollection<int> affectedVolunteerIds,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DispatchEventChangedAsync(
            Event @event,
            string changes,
            int? shiftId = null,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    public sealed class NoOpReminderScheduler : IReminderScheduler
    {
        public Task ScheduleShiftReminderAsync(
            ShiftSignup signup,
            Shift shift,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}