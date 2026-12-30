using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Repositry;

public interface ISkillRepository
{
    Task<IReadOnlyList<Skill>> GetAllAsync();
    Task<Skill?> GetByIdAsync(int id);
    Task<IReadOnlyList<Skill>> GetByIdsAsync(IReadOnlyCollection<int> ids);
    Task<bool> NameExistsAsync(string name, int? excludedId = null);
    Task<Skill> CreateAsync(Skill skill);
    Task UpdateAsync(Skill skill);
    Task DeleteAsync(Skill skill);
}
