using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs
{
    public class AssignDto
    {
        public record AssignUserRoleRequestDto(string RoleName);
        public record UpdateUserStatusRequestDto(bool IsActive);
        public record AssignUserRoleResponseDto(int UserId,
        string FullName,
        string Email, string NewRole,
        int UpdatedByAdminId);
    }
}
