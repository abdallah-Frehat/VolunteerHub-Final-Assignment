using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs
{
    public record AdminUserListItemDto(
    int Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    string RoleName,
    bool IsActive,
    DateTime CreatedAt);

    public record PagedResultDto<T>(
        IReadOnlyList<T> Items,
        int Page,
        int PageSize,
        int TotalCount,
        int TotalPages);
}
