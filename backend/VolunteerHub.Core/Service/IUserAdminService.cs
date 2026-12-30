using VolunteerHub.Core.DTOs;
using static VolunteerHub.Core.DTOs.AssignDto;

namespace VolunteerHub.Core.Service
{
    public interface IUserAdminService
    {
        Task<AssignUserRoleResponseDto> AssignRoleAsync(
            int targetUserId,
            AssignUserRoleRequestDto dto,
            int callerAdminId,
            string callerRole
        );

        Task SetUserActiveStatusAsync(
            int targetUserId,
            bool isActive,
            int callerAdminId,
            string callerRole
        );
        Task<PagedResultDto<AdminUserListItemDto>> GetUsersAsync(string callerRole, string? search = null,
    string? role = null, bool? isActive = null, int page = 1, int pageSize = 10);
    }
}