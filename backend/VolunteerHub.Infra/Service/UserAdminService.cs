using FluentValidation;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Service;
using static VolunteerHub.Core.DTOs.AssignDto;

namespace VolunteerHub.Infra.Service
{
    public class UserAdminService(
        IUserRepositry userRepository,
        IRoleRepository roleRepository,
        IValidator<AssignUserRoleRequestDto> assignRoleValidator
    ) : IUserAdminService
    {
        public async Task<AssignUserRoleResponseDto> AssignRoleAsync(
            int targetUserId,
            AssignUserRoleRequestDto dto,
            int callerAdminId,
            string callerRole
        )
        {
            await assignRoleValidator.ValidateAndThrowAsync(dto);

            if (!string.Equals(callerRole, Roles.Admin, StringComparison.OrdinalIgnoreCase))
                throw new ForbiddenException("Only Admin can assign roles");

            var targetUser = await userRepository.GetByIdAsync(targetUserId)
                ?? throw new NotFoundException("Target user not found");

            var targetRole = await roleRepository.GetByNameAsync(dto.RoleName.Trim())
                ?? throw new NotFoundException("Requested role does not exist");

            if (targetUser.Id == callerAdminId &&
                !string.Equals(targetRole.Name, Roles.Admin, StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException("Admin cannot remove their own Admin role");
            }

            targetUser.RoleId = targetRole.Id;
            targetUser.Role = targetRole;

            await userRepository.UpdateAsync(targetUser);

            return new AssignUserRoleResponseDto(
                targetUser.Id,
                targetUser.FullName,
                targetUser.Email,
                targetRole.Name,
                callerAdminId
            );
        }

        public async Task SetUserActiveStatusAsync(
            int targetUserId,
            bool isActive,
            int callerAdminId,
            string callerRole
        )
        {
            if (!string.Equals(callerRole, Roles.Admin, StringComparison.OrdinalIgnoreCase))
                throw new ForbiddenException("Only Admin can change user active status");

            var targetUser = await userRepository.GetByIdAsync(targetUserId)
                ?? throw new NotFoundException("Target user not found");

            if (targetUser.Id == callerAdminId && !isActive)
                throw new BadRequestException("Admin cannot deactivate their own account");

            targetUser.IsActive = isActive;
            await userRepository.UpdateAsync(targetUser);
        }
        public async Task<PagedResultDto<AdminUserListItemDto>> GetUsersAsync(
    string callerRole,
    string? search = null,
    string? role = null,
    bool? isActive = null,
    int page = 1,
    int pageSize = 10)
        {
            if (!string.Equals(callerRole, Roles.Admin, StringComparison.OrdinalIgnoreCase))
                throw new ForbiddenException("Only Admin can list or search users");

            var safePage = page < 1 ? 1 : page;
            var safePageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 100);

            var (users, totalCount) = await userRepository.GetPagedUsersAsync(
                search,
                role,
                isActive,
                safePage,
                safePageSize);

            var items = users.Select(u => new AdminUserListItemDto(
                u.Id,
                u.FullName,
                u.Email,
                u.PhoneNumber,
                u.Role?.Name ?? string.Empty,
                u.IsActive,
                u.CreatedAt
            )).ToList();

            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)safePageSize);

            return new PagedResultDto<AdminUserListItemDto>(
                items,
                safePage,
                safePageSize,
                totalCount,
                totalPages);
        }
    }
}