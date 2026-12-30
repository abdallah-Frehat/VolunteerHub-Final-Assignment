using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Notifications;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

public class NotificationService(INotificationRepository repository) : INotificationService
{
    public Task<PageResult<NotificationResponseDto>> GetMyNotificationsAsync(
        int userId, int page, int pageSize, CancellationToken cancellationToken = default)
        => repository.GetUserNotificationsAsync(userId, page, pageSize, cancellationToken);

    public async Task<UnreadCountResponseDto> GetMyUnreadCountAsync(int userId, CancellationToken cancellationToken = default)
    {
        var count = await repository.GetUnreadCountAsync(userId, cancellationToken);
        return new UnreadCountResponseDto(count);
    }

    public async Task MarkAsReadAsync(int userId, int notificationId, CancellationToken cancellationToken = default)
    {
        var found = await repository.MarkAsReadAsync(notificationId, userId, cancellationToken);
        if (!found)
        {
            // Scoped to current user; do not reveal other users' notifications.
            throw new NotFoundException($"Notification {notificationId} was not found.");
        }
    }

    public async Task<MarkAllReadResponseDto> MarkAllAsReadAsync(int userId, CancellationToken cancellationToken = default)
    {
        var updated = await repository.MarkAllAsReadAsync(userId, cancellationToken);
        return new MarkAllReadResponseDto(updated);
    }
}
