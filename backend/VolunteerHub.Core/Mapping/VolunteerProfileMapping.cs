using VolunteerHub.Core.DTOs.Skills;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Mapping;

public static class VolunteerProfileMapping
{
    public static VolunteerProfileResponseDto ToDto(this VolunteerProfile profile)
    {
        var skills = profile.VolunteerSkills
            .Where(join => join.Skill is not null)
            .Select(join => join.Skill!)
            .DistinctBy(skill => skill.Id)
            .OrderBy(skill => skill.Name)
            .Select(skill => new SkillResponseDto(skill.Id, skill.Name))
            .ToList();

        return new VolunteerProfileResponseDto(
            profile.Id,
            profile.UserId,
            profile.City,
            profile.DateOfBirth,
            profile.Bio,
            profile.TotalHours,
            profile.User?.PhotoUrl,
            skills);
    }
}