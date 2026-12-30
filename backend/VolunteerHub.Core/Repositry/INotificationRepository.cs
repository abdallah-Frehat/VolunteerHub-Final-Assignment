using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.DTOs.Notifications;

namespace VolunteerHub.Core.Repositry;

public interface INotificationRepository
{
    Task AddRangeAsync(IReadOnlyCollection<Notification> notifications, CancellationToken cancellationToken = default);
    Task<PageResult<NotificationResponseDto>> GetUserNotificationsAsync(int userId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<int> GetUnreadCountAsync(int userId, CancellationToken cancellationToken = default);
    Task<Notification?> GetByIdForUserAsync(int notificationId, int userId, CancellationToken cancellationToken = default);
    Task<bool> MarkAsReadAsync(int notificationId, int userId, CancellationToken cancellationToken = default);
    Task<int> MarkAllAsReadAsync(int userId, CancellationToken cancellationToken = default);
    Task<int?> GetEventCoordinatorIdAsync(int eventId, CancellationToken cancellationToken = default);
    /// <summary>Volunteers with a Pending or Approved sign-up for a shift that has not ended.</summary>
    Task<IReadOnlyList<int>> GetOpenSignupUserIdsAsync(int eventId, int? shiftId, CancellationToken cancellationToken = default);
    Task<ShiftNotificationContext?> GetShiftContextAsync(int shiftId, CancellationToken cancellationToken = default);
}

public sealed record ShiftNotificationContext(
    int ShiftId,
    int EventId,
    string ShiftTitle,
    string EventTitle,
    int CoordinatorId);
