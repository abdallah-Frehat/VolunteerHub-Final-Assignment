using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class EventsController(
        IEventService eventService,
        ICurrentUser currentUser) : ControllerBase
    {
        [HttpPost]
        [Authorize(Policy = AuthorizationPolicies.EventStaff)]
        public async Task<ActionResult<EventResponseDto>> Create([FromBody] CreateEventRequestDto request)
        {
            var created = await eventService.CreateEventAsync(request);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<PageResult<EventResponseDto>>> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
            [FromQuery] string? city = null,
            [FromQuery] int? skillId = null,
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] string? status = null,
            [FromQuery] bool? mine = null)
        {
            int? userId = null;
            string? role = null;

            try
            {
                userId = currentUser.UserId;
                role = currentUser.Role;
            }
            catch (UnauthorizedException)
            {
                userId = null;
                role = null;
            }

            var result = await eventService.GetVisibleEventsAsync(
                userId: userId,
                role: role,
                page: page,
                pageSize: pageSize,
                search: search,
                city: city,
                skillId: skillId,
                fromDate: fromDate,
                toDate: toDate,
                sortBy: sortBy,
                sortDir: sortDir,
                status: status,
                mine: mine);

            return Ok(result);
        }

        [HttpGet("{id:int}")]
        [AllowAnonymous]
        public async Task<ActionResult<EventResponseDto>> GetById(int id)
        {
            var ev = await eventService.GetEventByIdAsync(id);
            return Ok(ev);
        }

        [HttpPut("{id:int}")]
        [Authorize(Policy = AuthorizationPolicies.EventStaff)]
        public async Task<ActionResult<EventResponseDto>> Update(int id, [FromBody] UpdateEventRequestDto request)
        {
            var updated = await eventService.UpdateEventAsync(id, request);
            return Ok(updated);
        }

        [HttpPost("{id:int}/publish")]
        [Authorize(Policy = AuthorizationPolicies.EventStaff)]
        public async Task<ActionResult<EventResponseDto>> Publish(int id)
        {
            var published = await eventService.PublishEventAsync(id);
            return Ok(published);
        }

        [HttpDelete("{id:int}")]
        [Authorize(Policy = AuthorizationPolicies.EventStaff)]
        public async Task<IActionResult> Delete(int id)
        {
            await eventService.DeleteEventAsync(id);
            return NoContent();
        }

        [HttpPost("{id:int}/cancel")]
        [Authorize(Policy = AuthorizationPolicies.EventStaff)]
        public async Task<ActionResult<EventResponseDto>> Cancel(int id)
        {
            var cancelled = await eventService.CancelEventAsync(id);
            return Ok(cancelled);
        }
    }
}