using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Volunteers;

namespace VolunteerHub.Core.Repositry;

public interface IVolunteerRepository
{
    Task<PageResult<VolunteerListItemDto>> GetPagedAsync(
        string? search,
        string? city,
        int? skillId,
        int page,
        int pageSize,
        int? coordinatorScopeUserId = null);

    Task<VolunteerDetailDto?> GetDetailAsync(int userId, int? coordinatorScopeUserId = null);
}