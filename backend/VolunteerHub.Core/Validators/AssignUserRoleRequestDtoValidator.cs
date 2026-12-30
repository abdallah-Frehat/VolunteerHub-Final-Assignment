using System;
using System.Collections.Generic;
using System.Text;
using FluentValidation;
using VolunteerHub.Core.DTOs;

namespace VolunteerHub.Core.Validators
{

    public class AssignUserRoleRequestDtoValidator : AbstractValidator<AssignDto.AssignUserRoleRequestDto>
    {
        private static readonly string[] AllowedRoles = ["Admin", "Coordinator", "Volunteer"];

        public AssignUserRoleRequestDtoValidator()
        {
            RuleFor(x => x.RoleName)
                .NotEmpty().WithMessage("Role name is required.")
                .Must(role => AllowedRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
                .WithMessage("Role name must be one of: Admin, Coordinator, Volunteer.");
        }
    }
}