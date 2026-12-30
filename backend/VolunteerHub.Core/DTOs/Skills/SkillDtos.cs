namespace VolunteerHub.Core.DTOs.Skills;

public sealed record CreateSkillRequestDto(string Name);

public sealed record UpdateSkillRequestDto(string Name);

public sealed record SkillResponseDto(int Id, string Name);
