using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;

namespace VolunteerHub.Core.Service;

public static class EventReadOnlyRule
{
    public static void EnsureEditable(Event @event)
    {
        if (string.Equals(@event.Status, "Completed", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException(
                "This event is completed and is read-only. It can no longer be modified.");
        }
    }
}