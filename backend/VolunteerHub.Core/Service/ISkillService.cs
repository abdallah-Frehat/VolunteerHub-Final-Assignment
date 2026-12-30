using VolunteerHub.Core.DTOs.Skills;

namespace VolunteerHub.Core.Service;

public interface ISkillService
{
    Task<SkillResponseDto> CreateAsync(CreateSkillRequestDto dto);
    Task<IReadOnlyList<SkillResponseDto>> GetAllAsync();
    Task<SkillResponseDto> GetByIdAsync(int id);
    Task<SkillResponseDto> UpdateAsync(int id, UpdateSkillRequestDto dto);
    Task DeleteAsync(int id);
}
