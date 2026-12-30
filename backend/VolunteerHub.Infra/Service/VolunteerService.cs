using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Volunteers;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

public class VolunteerService(IVolunteerRepository repository) : IVolunteerService
{
    public Task<PageResult<VolunteerListItemDto>> GetPageAsync(
        string? search,
        string? city,
        int? skillId,
        int page,
        int pageSize,
        int? coordinatorScopeUserId = null)
        => repository.GetPagedAsync(search, city, skillId, page, pageSize, coordinatorScopeUserId);

    public async Task<VolunteerDetailDto> GetByIdAsync(int userId, int? coordinatorScopeUserId = null)
    {
        return await repository.GetDetailAsync(userId, coordinatorScopeUserId)
            ?? throw new NotFoundException($"Volunteer {userId} was not found.");
    }
}