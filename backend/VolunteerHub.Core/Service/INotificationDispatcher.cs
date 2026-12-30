using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Service
{
    public interface INotificationDispatcher
    {
        Task DispatchNewSignupAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default);
        Task DispatchSignupApprovedAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default);
        Task DispatchSignupRejectedAsync(ShiftSignup signup, Shift shift, string? reason = null, CancellationToken cancellationToken = default);
        /// <summary>The volunteer cancelled their own sign-up.</summary>
        Task DispatchSignupCancelledAsync(ShiftSignup signup, CancellationToken cancellationToken = default);
        Task DispatchEventCancelledAsync(Event @event, IReadOnlyCollection<int> affectedVolunteerIds, CancellationToken cancellationToken = default);

        /// <summary>
        /// Tells the volunteers with an open sign-up for a shift that has not ended.
        /// With <paramref name="shiftId"/>, only those of that shift.
        /// </summary>
        Task DispatchEventChangedAsync(Event @event, string changes, int? shiftId = null, CancellationToken cancellationToken = default);
    }

    public interface IReminderScheduler
    {
        Task ScheduleShiftReminderAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default);
    }
}