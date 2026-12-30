using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Service
{
    public interface IEventService
    {
        Task<EventResponseDto> CreateEventAsync(CreateEventRequestDto request);
        Task<EventResponseDto> GetEventByIdAsync(int id);
        Task<PageResult<EventResponseDto>> GetVisibleEventsAsync(
            int? userId = null,
            string? role = null,
            int page = 1,
            int pageSize = 10,
            string? search = null,
            string? city = null,
            int? skillId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sortBy = null,
            string? sortDir = null,
            string? status = null,
            bool? mine = null);
        Task<EventResponseDto> UpdateEventAsync(int id, UpdateEventRequestDto request);
        Task<EventResponseDto> PublishEventAsync(int id);
        Task DeleteEventAsync(int id);
        Task<EventResponseDto> CancelEventAsync(int id);
    }
}