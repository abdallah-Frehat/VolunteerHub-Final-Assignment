using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service
{

    public class EventOwnershipGuard(
        IEventRepository eventRepository,
        ICurrentUser currentUser) : IEventOwnershipGuard
    {
        public async Task<Event> EnsureOwnerAsync(int eventId)
        {
            // The Project Brief requires loading the Event before any ownership
            // decision, including the Admin bypass.
            var @event = await eventRepository.GetByIdAsync(eventId)
                ?? throw new NotFoundException($"Event {eventId} was not found.");

            // Identity comes only from trusted JWT claims via ICurrentUser.
            var userId = currentUser.UserId;
            var role = currentUser.Role;

            if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
            {
                return @event;
            }

            if (string.Equals(role, Roles.Coordinator, StringComparison.OrdinalIgnoreCase) &&
                @event.CoordinatorId == userId)
            {
                return @event;
            }

            throw new ForbiddenException("You do not have permission to access this event.");
        }
    }
}
