using FluentValidation;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.DTOs;

namespace VolunteerHub.Core.Validators
{

    public  class LoginRequestDtoValidator : AbstractValidator<Auth.LoginRequestDto>
    {
        public LoginRequestDtoValidator()
        {
            RuleFor(x => x.Email)
                .NotEmpty().WithMessage("Email is required.")
                .EmailAddress().WithMessage("Invalid email format.")
                .MaximumLength(150).WithMessage("Email must not exceed 150 characters.");

            RuleFor(x => x.Password)
                .NotEmpty().WithMessage("Password is required.");
        }
    }
}