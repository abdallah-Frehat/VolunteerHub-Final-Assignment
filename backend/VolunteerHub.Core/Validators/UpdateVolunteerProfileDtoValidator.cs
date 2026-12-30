using FluentValidation;
using VolunteerHub.Core.DTOs.VolunteerProfiles;

namespace VolunteerHub.Core.Validators;

public class UpdateVolunteerProfileDtoValidator : AbstractValidator<UpdateVolunteerProfileDto>
{
    public UpdateVolunteerProfileDtoValidator()
    {
        RuleFor(x => x.City)
            .MaximumLength(100);

        RuleFor(x => x.Bio)
            .MaximumLength(500);

        RuleFor(x => x.DateOfBirth)
            .Must(d => d!.Value.Date < DateTime.UtcNow.Date)
            .When(x => x.DateOfBirth.HasValue)
            .WithMessage("Date of birth must be in the past.");
    }
}