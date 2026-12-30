using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[ApiController]
[Route("api")]
public class ShiftsController(
    IShiftService shiftService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("events/{eventId:int}/shifts")]
    [Authorize(Policy = AuthorizationPolicies.EventStaff)]
    public async Task<ActionResult<ShiftResponseDto>> Create(
        int eventId,
        [FromBody] CreateShiftRequestDto request)
    {
        var created = await shiftService.CreateShiftAsync(eventId, request);
        return Created($"/api/shifts/{created.Id}", created);
    }

    [HttpPut("shifts/{shiftId:int}")]
    [Authorize(Policy = AuthorizationPolicies.EventStaff)]
    public async Task<ActionResult<ShiftResponseDto>> Update(
        int shiftId,
        [FromBody] UpdateShiftRequestDto request)
    {
        var updated = await shiftService.UpdateShiftAsync(shiftId, request);
        return Ok(updated);
    }

    [HttpPost("shifts/{shiftId:int}/signup")]
    [Authorize(Policy = AuthorizationPolicies.VolunteerOnly)]
    public async Task<ActionResult<ShiftSignupResponseDto>> SignUp(int shiftId)
    {
        var signup = await shiftService.SignUpAsync(shiftId, currentUser.UserId);
        return StatusCode(StatusCodes.Status201Created, signup);
    }

    [HttpGet("events/{eventId:int}/signups/pending")]
    [Authorize(Policy = AuthorizationPolicies.EventStaff)]
    public async Task<ActionResult<IReadOnlyList<ShiftSignupResponseDto>>> GetPendingSignups(
        int eventId)
    {
        var pending = await shiftService.GetPendingSignupsAsync(eventId);
        return Ok(pending);
    }

    [HttpGet("shifts/{shiftId:int}/roster")]
    [Authorize(Policy = AuthorizationPolicies.EventStaff)]
    public async Task<ActionResult<IReadOnlyList<ShiftRosterEntryDto>>> GetShiftRoster(int shiftId)
    {
        var roster = await shiftService.GetShiftRosterAsync(shiftId);
        return Ok(roster);
    }

    [HttpPost("signups/{signupId:int}/approve")]
    [Authorize(Policy = AuthorizationPolicies.EventStaff)]
    public async Task<ActionResult<ShiftSignupResponseDto>> ApproveSignup(int signupId)
    {
        var approved = await shiftService.ApproveSignupAsync(signupId);
        return Ok(approved);
    }

    [HttpPost("signups/{signupId:int}/reject")]
    [Authorize(Policy = AuthorizationPolicies.EventStaff)]
    public async Task<ActionResult<ShiftSignupResponseDto>> RejectSignup(
        int signupId,
        [FromBody] RejectSignupRequestDto? request = null)
    {
        var rejected = await shiftService.RejectSignupAsync(signupId, request?.Reason);
        return Ok(rejected);
    }
    [HttpPost("signups/{signupId:int}/cancel")]
    [Authorize]
    public async Task<ActionResult<ShiftSignupResponseDto>> CancelSignup(int signupId)
    {
        var cancelled = await shiftService.CancelSignupAsync(signupId, currentUser.UserId);
        return Ok(cancelled);
    }
}