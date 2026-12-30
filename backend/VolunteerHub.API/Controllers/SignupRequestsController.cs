using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[ApiController]
[Route("api/signups")]
[Authorize(Policy = AuthorizationPolicies.EventStaff)]
public class SignupRequestsController(ISignupRequestService signupRequests) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PageResult<SignupRequestDto>>> GetRequests(
        [FromQuery] string? status = null,
        [FromQuery] int? eventId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
        => Ok(await signupRequests.GetRequestsAsync(status, eventId, page, pageSize));

    [HttpGet("pending-events")]
    public async Task<ActionResult<IReadOnlyList<EventWithPendingSignupsDto>>> GetEventsWithPending()
        => Ok(await signupRequests.GetEventsWithPendingAsync());
}
