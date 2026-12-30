using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;


[ApiController]
[Route("api/me")]
[Authorize(Policy = AuthorizationPolicies.VolunteerOnly)]
public class MyShiftsController(
    IShiftService shiftService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("shifts")]
    public async Task<ActionResult<IReadOnlyList<MyShiftItemDto>>> GetMyShifts(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
        => Ok(await shiftService.GetMyShiftsAsync(currentUser.UserId, from, to));
}
