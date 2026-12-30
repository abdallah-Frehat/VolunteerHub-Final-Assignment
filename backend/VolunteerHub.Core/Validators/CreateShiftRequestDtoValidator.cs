using FluentValidation;
using VolunteerHub.Core.DTOs.Shifts;

namespace VolunteerHub.Core.Validators;

public sealed class CreateShiftRequestDtoValidator : AbstractValidator<CreateShiftRequestDto>
{
    public CreateShiftRequestDtoValidator()
    {
        RuleFor(x => x.StartTime)
            .Must(value => value != default)
            .WithMessage("StartTime is required.");

        RuleFor(x => x.EndTime)
            .Must(value => value != default)
            .WithMessage("EndTime is required.");

        RuleFor(x => x.EndTime)
            .GreaterThan(x => x.StartTime)
            .WithMessage("EndTime must be after StartTime.");

        RuleFor(x => x.Capacity)
            .GreaterThan(0)
            .WithMessage("Capacity must be a positive number.");

        RuleFor(x => x.Title)
            .MaximumLength(150)
            .When(x => !string.IsNullOrWhiteSpace(x.Title))
            .WithMessage("Title must not exceed 150 characters.");
    }
}
