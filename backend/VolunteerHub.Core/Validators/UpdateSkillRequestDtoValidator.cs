using FluentValidation;
using VolunteerHub.Core.DTOs.Skills;

namespace VolunteerHub.Core.Validators;

public sealed class UpdateSkillRequestDtoValidator : AbstractValidator<UpdateSkillRequestDto>
{
    public UpdateSkillRequestDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Skill name is required.")
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("Skill name cannot be whitespace only.")
            .MaximumLength(100).WithMessage("Skill name must not exceed 100 characters.");
    }
}
