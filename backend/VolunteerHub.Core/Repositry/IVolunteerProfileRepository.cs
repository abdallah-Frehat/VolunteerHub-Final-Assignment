using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Repositry;

public interface IVolunteerProfileRepository
{
    Task<VolunteerProfile?> GetByUserIdAsync(int userId);
    Task<VolunteerProfile> CreateAsync(VolunteerProfile profile);
    Task UpdateAsync(VolunteerProfile profile);
    Task ReplaceSkillsAsync(VolunteerProfile profile, IReadOnlyCollection<Skill> skills);
    Task<IReadOnlyList<ShiftSignup>> GetAttendedSignupsByUserIdAsync(int userId);
}