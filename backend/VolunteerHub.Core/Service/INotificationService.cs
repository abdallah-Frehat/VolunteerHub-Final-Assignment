using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Notifications;

namespace VolunteerHub.Core.Service;

public interface INotificationService
{
    Task<PageResult<NotificationResponseDto>> GetMyNotificationsAsync(int userId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<UnreadCountResponseDto> GetMyUnreadCountAsync(int userId, CancellationToken cancellationToken = default);
    Task MarkAsReadAsync(int userId, int notificationId, CancellationToken cancellationToken = default);
    Task<MarkAllReadResponseDto> MarkAllAsReadAsync(int userId, CancellationToken cancellationToken = default);
}
