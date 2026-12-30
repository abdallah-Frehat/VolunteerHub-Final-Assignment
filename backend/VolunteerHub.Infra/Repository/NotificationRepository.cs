using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Notifications;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository;

public class NotificationRepository(AppDbContext db) : INotificationRepository
{
    public async Task AddRangeAsync(IReadOnlyCollection<Notification> notifications, CancellationToken cancellationToken = default)
    {
        if (notifications.Count == 0)
        {
            return;
        }

        await db.Notifications.AddRangeAsync(notifications, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<PageResult<NotificationResponseDto>> GetUserNotificationsAsync(
        int userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId);

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationResponseDto(
                n.Id,
                n.Title,
                n.Message,
                n.Link,
                n.IsRead,
                n.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PageResult<NotificationResponseDto>(items, page, pageSize, total);
    }

    public async Task<int> GetUnreadCountAsync(int userId, CancellationToken cancellationToken = default)
    {
        return await db.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead, cancellationToken);
    }

    public Task<Notification?> GetByIdForUserAsync(int notificationId, int userId, CancellationToken cancellationToken = default)
    {
        return db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, cancellationToken);
    }

    public async Task<bool> MarkAsReadAsync(int notificationId, int userId, CancellationToken cancellationToken = default)
    {
        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, cancellationToken);

        if (notification is null)
        {
            return false;
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await db.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task<int> MarkAllAsReadAsync(int userId, CancellationToken cancellationToken = default)
    {
        return await db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.IsRead, true), cancellationToken);
    }

    public Task<int?> GetEventCoordinatorIdAsync(int eventId, CancellationToken cancellationToken = default)
    {
        return db.Events
            .AsNoTracking()
            .Where(e => e.Id == eventId)
            .Select(e => (int?)e.CoordinatorId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>> GetOpenSignupUserIdsAsync(
        int eventId,
        int? shiftId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        return await db.ShiftSignups
            .AsNoTracking()
            .Where(s => s.Shift!.EventId == eventId &&
                (shiftId == null || s.ShiftId == shiftId) &&
                s.Shift.EndTime > now &&
                (s.Status == ShiftSignupStatuses.Pending || s.Status == ShiftSignupStatuses.Approved))
            .Select(s => s.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task<ShiftNotificationContext?> GetShiftContextAsync(int shiftId, CancellationToken cancellationToken = default)
    {
        return db.Shifts
            .AsNoTracking()
            .Where(s => s.Id == shiftId)
            .Select(s => new ShiftNotificationContext(
                s.Id,
                s.EventId,
                s.Title,
                s.Event != null ? s.Event.Title : $"Event {s.EventId}",
                s.Event != null ? s.Event.CoordinatorId : 0))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
