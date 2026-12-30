using FluentValidation;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.DTOs;

namespace VolunteerHub.Core.Validators
{
    public class UpdateEventValidator : AbstractValidator<UpdateEventRequestDto>
    {
        private static readonly string[] AllowedStatuses = ["Draft", "Published"];

        public UpdateEventValidator()
        {
            RuleFor(x => x.Title)
                .NotEmpty().WithMessage("Title is required.")
                .MaximumLength(150).WithMessage("Title must not exceed 150 characters.");

            RuleFor(x => x.Description)
                .NotEmpty().WithMessage("Description is required.")
                .MaximumLength(2000).WithMessage("Description must not exceed 2000 characters.");

            RuleFor(x => x.Location)
                .NotEmpty().WithMessage("Location is required.")
                .MaximumLength(250).WithMessage("Location must not exceed 250 characters.");

            RuleFor(x => x.City)
                .NotEmpty().WithMessage("City is required.")
                .MaximumLength(100).WithMessage("City must not exceed 100 characters.");

            RuleFor(x => x.StartDate)
                .NotEmpty().WithMessage("StartDate is required.")
                .Must(d => d != default).WithMessage("StartDate must be a valid date.");

            RuleFor(x => x.EndDate)
                .NotEmpty().WithMessage("EndDate is required.")
                .GreaterThan(x => x.StartDate).WithMessage("EndDate must be after StartDate.");

            RuleFor(x => x.CoverImageUrl)
                .MaximumLength(500)
                .When(x => !string.IsNullOrWhiteSpace(x.CoverImageUrl))
                .WithMessage("CoverImageUrl must not exceed 500 characters.");

            RuleFor(x => x.GroupLink).MustBeGroupLink();

            RuleFor(x => x.Status)
                .Must(status => AllowedStatuses.Contains(status!.Trim(), StringComparer.OrdinalIgnoreCase))
                .When(x => !string.IsNullOrWhiteSpace(x.Status))
                .WithMessage("Status must be Draft or Published.");

            RuleFor(x => x.RequiredSkillIds)
                .NotNull().WithMessage("RequiredSkillIds is required.")
                .Must(ids => ids!.Count > 0).WithMessage("At least one required skill must be selected.")
                .Must(ids => ids!.All(id => id > 0)).WithMessage("Skill IDs must be positive integers.");
        }
    }
}