using Hangfire;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

/// <summary>
/// M87: persists in-app notifications for M75 dispatch contracts, and queues the matching email
/// (one Hangfire job per volunteer, so a retry never repeats the emails of the others).
/// </summary>
public sealed class NotificationDispatcher(
    INotificationRepository notificationRepository,
    IBackgroundJobClient backgroundJobClient) : INotificationDispatcher
{
    public Task DispatchSignupCancelledAsync(ShiftSignup signup, CancellationToken cancellationToken = default)
    {
        backgroundJobClient.Enqueue<SignupEmailJob>(job => job.SendSignupCancelledAsync(signup.Id));
        return Task.CompletedTask;
    }

    public async Task DispatchNewSignupAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default)
    {
        backgroundJobClient.Enqueue<SignupEmailJob>(job => job.SendSignupReceivedAsync(signup.Id));

        var context = await notificationRepository.GetShiftContextAsync(shift.Id, cancellationToken);
        var eventId = context?.EventId ?? shift.EventId;
        var eventTitle = context?.EventTitle ?? $"Event {eventId}";
        var shiftTitle = context?.ShiftTitle ?? (string.IsNullOrWhiteSpace(shift.Title) ? $"Shift {shift.Id}" : shift.Title);
        var coordinatorId = context?.CoordinatorId ?? await notificationRepository.GetEventCoordinatorIdAsync(eventId, cancellationToken);

        if (coordinatorId is null or <= 0)
        {
            return; // no persisted coordinator to notify
        }

        // Recipient is the owning Coordinator (persisted Event owner), never the volunteer.
        var notification = new Notification
        {
            UserId = coordinatorId.Value,
            Title = "New volunteer sign-up",
            Message = $"A volunteer signed up for \"{shiftTitle}\" in \"{eventTitle}\" and is awaiting review.",
            Link = $"/events/{eventId}",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        };

        await notificationRepository.AddRangeAsync([notification], cancellationToken);
    }

    public async Task DispatchSignupApprovedAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default)
    {
        var context = await notificationRepository.GetShiftContextAsync(shift.Id, cancellationToken);
        var eventId = context?.EventId ?? shift.EventId;
        var eventTitle = context?.EventTitle ?? $"Event {eventId}";
        var shiftTitle = context?.ShiftTitle ?? (string.IsNullOrWhiteSpace(shift.Title) ? $"Shift {shift.Id}" : shift.Title);

        var notification = new Notification
        {
            UserId = signup.UserId,
            Title = "Sign-up approved",
            Message = $"Your sign-up for \"{shiftTitle}\" in \"{eventTitle}\" was approved.",
            Link = $"/events/{eventId}",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        };

        await notificationRepository.AddRangeAsync([notification], cancellationToken);

        backgroundJobClient.Enqueue<SignupEmailJob>(job =>
            job.SendSignupApprovedAsync(signup.Id));
    }

    public async Task DispatchSignupRejectedAsync(ShiftSignup signup, Shift shift, string? reason = null, CancellationToken cancellationToken = default)
    {
        var context = await notificationRepository.GetShiftContextAsync(shift.Id, cancellationToken);
        var eventId = context?.EventId ?? shift.EventId;
        var eventTitle = context?.EventTitle ?? $"Event {eventId}";
        var shiftTitle = context?.ShiftTitle ?? (string.IsNullOrWhiteSpace(shift.Title) ? $"Shift {shift.Id}" : shift.Title);
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        var message = trimmedReason is null
            ? $"Your sign-up for \"{shiftTitle}\" in \"{eventTitle}\" was rejected."
            : $"Your sign-up for \"{shiftTitle}\" in \"{eventTitle}\" was rejected. Reason: {trimmedReason}";

        var notification = new Notification
        {
            UserId = signup.UserId,
            Title = "Sign-up rejected",
            Message = message,
            Link = $"/events/{eventId}",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        };

        await notificationRepository.AddRangeAsync([notification], cancellationToken);

        backgroundJobClient.Enqueue<SignupEmailJob>(job => job.SendSignupRejectedAsync(signup.Id));
    }

    public async Task DispatchEventCancelledAsync(Event @event, IReadOnlyCollection<int> affectedVolunteerIds, CancellationToken cancellationToken = default)
    {
        var recipients = affectedVolunteerIds
            .Where(id => id > 0)
            .Distinct()
            .ToList();

        if (recipients.Count == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var title = "Event cancelled";
        var eventTitle = string.IsNullOrWhiteSpace(@event.Title) ? $"Event {@event.Id}" : @event.Title;
        var message = $"The event \"{eventTitle}\" was cancelled. Any affected sign-ups were cancelled.";
        var link = $"/events/{@event.Id}";

        var notifications = recipients.Select(userId => new Notification
        {
            UserId = userId,
            Title = title,
            Message = message,
            Link = link,
            IsRead = false,
            CreatedAt = now
        }).ToList();

        await notificationRepository.AddRangeAsync(notifications, cancellationToken);

        foreach (var userId in recipients)
        {
            backgroundJobClient.Enqueue<SignupEmailJob>(job => job.SendEventCancelledAsync(@event.Id, userId));
        }
    }

    public async Task DispatchEventChangedAsync(Event @event, string changes, int? shiftId = null, CancellationToken cancellationToken = default)
    {
        var recipients = await notificationRepository.GetOpenSignupUserIdsAsync(@event.Id, shiftId, cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        await notificationRepository.AddRangeAsync(recipients.Select(userId => new Notification
        {
            UserId = userId,
            Title = "Event updated",
            Message = $"The event \"{@event.Title}\" was updated. Changed: {changes}.",
            Link = $"/events/{@event.Id}",
            IsRead = false,
            CreatedAt = now
        }).ToList(), cancellationToken);

        foreach (var userId in recipients)
        {
            backgroundJobClient.Enqueue<SignupEmailJob>(job => job.SendEventChangedAsync(@event.Id, userId, changes));
        }
    }
}
