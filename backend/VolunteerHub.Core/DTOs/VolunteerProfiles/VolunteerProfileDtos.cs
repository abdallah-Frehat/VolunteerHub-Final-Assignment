using VolunteerHub.Core.DTOs.Skills;

namespace VolunteerHub.Core.DTOs.VolunteerProfiles;

public record UpdateVolunteerProfileDto(string? City, DateTime? DateOfBirth, string? Bio);

public sealed record SelectVolunteerSkillsRequestDto(IReadOnlyList<int>? SkillIds);

public record VolunteerProfileResponseDto(
    int Id,
    int UserId,
    string? City,
    DateTime? DateOfBirth,
    string? Bio,
    decimal TotalHours,
    string? PhotoUrl,
    IReadOnlyList<SkillResponseDto> Skills)
{
    // Allows callers to omit the skills collection.
    // non-null collection.
    public VolunteerProfileResponseDto(
        int id,
        int userId,
        string? city,
        DateTime? dateOfBirth,
        string? bio,
        decimal totalHours,
        string? photoUrl)
        : this(id, userId, city, dateOfBirth, bio, totalHours, photoUrl, Array.Empty<SkillResponseDto>())
    {
    }
}
