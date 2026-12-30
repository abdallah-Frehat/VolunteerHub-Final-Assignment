using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using static VolunteerHub.Core.DTOs.AssignDto;

namespace VolunteerHub.API.Controllers
{
    [ApiController]
    [Route("api/admin/users")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public class AdminUsersController(
        IUserAdminService userAdminService,
        ICurrentUser currentUser) : ControllerBase
    {
        [HttpPut("{userId:int}/role")]
        public async Task<ActionResult<AssignUserRoleResponseDto>> AssignRole(
            int userId,
            [FromBody] AssignUserRoleRequestDto dto
        )
        {
            var result = await userAdminService.AssignRoleAsync(
                userId,
                dto,
                currentUser.UserId,
                currentUser.Role);

            return Ok(result);
        }

        [HttpPatch("{userId:int}/active-status")]
        public async Task<IActionResult> SetUserActiveStatus(
            int userId,
            [FromBody] UpdateUserActiveStatusRequestDto dto
        )
        {
            await userAdminService.SetUserActiveStatusAsync(
                userId,
                dto.IsActive,
                currentUser.UserId,
                currentUser.Role);

            return NoContent();
        }

        [HttpGet]
        public async Task<ActionResult<PagedResultDto<AdminUserListItemDto>>> GetUsers(
            [FromQuery] string? search,
            [FromQuery] string? role,
            [FromQuery] bool? isActive,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            var result = await userAdminService.GetUsersAsync(
                currentUser.Role,
                search,
                role,
                isActive,
                page,
                pageSize);

            return Ok(result);
        }
    }
}