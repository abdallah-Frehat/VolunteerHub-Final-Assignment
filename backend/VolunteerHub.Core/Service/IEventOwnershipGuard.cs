using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Service;

/// <summary>
/// Reusable ownership check for all operations that act on a specific Event.
/// Returns the loaded Event so callers do not need a second database query.
/// </summary>
public interface IEventOwnershipGuard
{
    Task<Event> EnsureOwnerAsync(int eventId);
}
