using FluentValidation;
using VolunteerHub.Core.DTOs.Skills;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

public class SkillService(
    ISkillRepository repository,
    IValidator<CreateSkillRequestDto> createValidator,
    IValidator<UpdateSkillRequestDto> updateValidator) : ISkillService
{
    public async Task<SkillResponseDto> CreateAsync(CreateSkillRequestDto dto)
    {
        var normalized = dto with { Name = dto.Name?.Trim() ?? string.Empty };
        await createValidator.ValidateAndThrowAsync(normalized);

        if (await repository.NameExistsAsync(normalized.Name))
        {
            throw new ConflictException("A skill with this name already exists.");
        }

        var skill = await repository.CreateAsync(new Skill { Name = normalized.Name });
        return ToDto(skill);
    }

    public async Task<IReadOnlyList<SkillResponseDto>> GetAllAsync()
    {
        var skills = await repository.GetAllAsync();
        return skills.Select(ToDto).ToList();
    }

    public async Task<SkillResponseDto> GetByIdAsync(int id)
    {
        EnsureValidId(id);

        var skill = await repository.GetByIdAsync(id)
            ?? throw new NotFoundException($"Skill {id} was not found.");

        return ToDto(skill);
    }

    public async Task<SkillResponseDto> UpdateAsync(int id, UpdateSkillRequestDto dto)
    {
        EnsureValidId(id);

        var normalized = dto with { Name = dto.Name?.Trim() ?? string.Empty };
        await updateValidator.ValidateAndThrowAsync(normalized);

        var skill = await repository.GetByIdAsync(id)
            ?? throw new NotFoundException($"Skill {id} was not found.");

        if (!string.Equals(skill.Name, normalized.Name, StringComparison.Ordinal) &&
            await repository.NameExistsAsync(normalized.Name, excludedId: id))
        {
            throw new ConflictException("A skill with this name already exists.");
        }

        skill.Name = normalized.Name;
        await repository.UpdateAsync(skill);

        return ToDto(skill);
    }

    public async Task DeleteAsync(int id)
    {
        EnsureValidId(id);

        var skill = await repository.GetByIdAsync(id)
            ?? throw new NotFoundException($"Skill {id} was not found.");

        await repository.DeleteAsync(skill);
    }

    private static void EnsureValidId(int id)
    {
        if (id <= 0)
        {
            throw new BadRequestException("Skill id must be a positive integer.");
        }
    }

    private static SkillResponseDto ToDto(Skill skill) => new(skill.Id, skill.Name);
}
