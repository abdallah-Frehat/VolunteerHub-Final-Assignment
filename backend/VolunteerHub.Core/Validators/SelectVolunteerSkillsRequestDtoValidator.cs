using FluentValidation;
using VolunteerHub.Core.DTOs.VolunteerProfiles;

namespace VolunteerHub.Core.Validators;

public sealed class SelectVolunteerSkillsRequestDtoValidator : AbstractValidator<SelectVolunteerSkillsRequestDto>
{
    public SelectVolunteerSkillsRequestDtoValidator()
    {
        RuleFor(x => x.SkillIds)
            .NotNull().WithMessage("Skill IDs are required.");

        RuleForEach(x => x.SkillIds!)
            .GreaterThan(0).WithMessage("Every skill ID must be a positive integer.");

        RuleFor(x => x.SkillIds!)
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .When(x => x.SkillIds is not null)
            .WithMessage("Duplicate skill IDs are not allowed.");
    }
}
