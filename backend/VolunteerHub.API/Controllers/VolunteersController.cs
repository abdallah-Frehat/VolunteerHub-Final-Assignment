using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Volunteers;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[Route("api/volunteers")]
[ApiController]
[Authorize(Policy = AuthorizationPolicies.EventStaff)]
public class VolunteersController(
    IVolunteerService volunteerService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PageResult<VolunteerListItemDto>>> GetAll(
        [FromQuery] string? search,
        [FromQuery] string? city,
        [FromQuery] int? skillId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var scopeCoordinatorId = ResolveCoordinatorScope();
        return Ok(await volunteerService.GetPageAsync(search, city, skillId, page, pageSize, scopeCoordinatorId));
    }

    [HttpGet("{userId:int}")]
    public async Task<ActionResult<VolunteerDetailDto>> GetById(int userId)
    {
        var scopeCoordinatorId = ResolveCoordinatorScope();
        return Ok(await volunteerService.GetByIdAsync(userId, scopeCoordinatorId));
    }

    // M76 / M46: Admin sees all volunteers; a Coordinator sees only volunteers
    // with signups in Events they own. Ownership comes from persisted data.
    private int? ResolveCoordinatorScope()
    {
        if (string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(currentUser.Role, "Coordinator", StringComparison.OrdinalIgnoreCase))
        {
            return currentUser.UserId;
        }
        
        throw new ForbiddenException("You do not have permission to view volunteers.");
    }
}