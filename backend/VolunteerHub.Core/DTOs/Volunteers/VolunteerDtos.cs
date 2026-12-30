namespace VolunteerHub.Core.DTOs.Volunteers;

public record VolunteerListItemDto(
    int UserId, string FullName, string Email, string? PhoneNumber,
    string? City, decimal TotalHours, bool IsActive);

public record VolunteerSkillDto(int Id, string Name);

public record VolunteerDetailDto(
    int UserId, string FullName, string Email, string? PhoneNumber,
    string? PhotoUrl, bool IsActive, DateTime CreatedAt,
    string? City, DateTime? DateOfBirth, string? Bio, decimal TotalHours,
    List<VolunteerSkillDto> Skills);