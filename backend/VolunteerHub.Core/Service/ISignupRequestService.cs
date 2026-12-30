using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Shifts;

namespace VolunteerHub.Core.Service;

// Sign-ups across events: an Admin reads all of them, a Coordinator only those of their own events.
public interface ISignupRequestService
{
    Task<IReadOnlyList<EventWithPendingSignupsDto>> GetEventsWithPendingAsync();

    Task<PageResult<SignupRequestDto>> GetRequestsAsync(
        string? status, int? eventId, int page, int pageSize);
}
