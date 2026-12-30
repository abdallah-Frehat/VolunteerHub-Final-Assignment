using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ShiftQrController(IShiftQrService shiftQrService) : ControllerBase
    {
        [HttpGet("{id:int}/qr")]
        [Authorize(Policy = AuthorizationPolicies.EventStaff)]
        public async Task<IActionResult> GetShiftQr(int id, CancellationToken cancellationToken)
        {
            var pngBytes = await shiftQrService.GetShiftQrAsync(id, cancellationToken);
            return File(pngBytes, "image/png");
        }

        [HttpPost("{id:int}/check-in")]
        [Authorize]
        public async Task<IActionResult> CheckIn(
            int id,
            [FromQuery] string? token,
            [FromBody] ShiftCheckInRequest? request,
            CancellationToken cancellationToken)
        {
            var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized();
            }

            var resolvedToken = !string.IsNullOrWhiteSpace(request?.Token)
                ? request.Token
                : token ?? string.Empty;

            var result = await shiftQrService.CheckInAsync(id, userId, resolvedToken, cancellationToken);
            return Ok(result);
        }

        [HttpPost("{id:int}/manual-check-in")]
        [Authorize(Policy = AuthorizationPolicies.EventStaff)]
        public async Task<IActionResult> ManualCheckIn(
            int id,
            [FromBody] ManualCheckInRequest request,
            CancellationToken cancellationToken)
        {
            var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var roleClaim = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

            if (!int.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized();
            }

            if (request is null || request.VolunteerId <= 0)
            {
                return BadRequest("A valid VolunteerId is required.");
            }

            var result = await shiftQrService.ManualCheckInAsync(
                id,
                userId,
                roleClaim,
                request.VolunteerId,
                cancellationToken);

            return Ok(result);
        }
    }
}