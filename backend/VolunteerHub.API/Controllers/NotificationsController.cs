using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Notifications;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public class NotificationsController(
    INotificationService notificationService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PageResult<NotificationResponseDto>>> GetMine(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var result = await notificationService.GetMyNotificationsAsync(currentUser.UserId, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountResponseDto>> GetUnreadCount(CancellationToken cancellationToken = default)
    {
        var result = await notificationService.GetMyUnreadCountAsync(currentUser.UserId, cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id, CancellationToken cancellationToken = default)
    {
        await notificationService.MarkAsReadAsync(currentUser.UserId, id, cancellationToken);
        return NoContent();
    }

    [HttpPatch("read-all")]
    public async Task<ActionResult<MarkAllReadResponseDto>> MarkAllAsRead(CancellationToken cancellationToken = default)
    {
        var result = await notificationService.MarkAllAsReadAsync(currentUser.UserId, cancellationToken);
        return Ok(result);
    }
}
