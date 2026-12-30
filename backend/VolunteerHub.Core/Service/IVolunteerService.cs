using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Volunteers;

namespace VolunteerHub.Core.Service;

public interface IVolunteerService
{
    Task<PageResult<VolunteerListItemDto>> GetPageAsync(
        string? search,
        string? city,
        int? skillId,
        int page,
        int pageSize,
        int? coordinatorScopeUserId = null);

    Task<VolunteerDetailDto> GetByIdAsync(int userId, int? coordinatorScopeUserId = null);
}