using System;
using System.Collections.Generic;
using System.Text;
namespace VolunteerHub.Core.DTOs
{
    public record RegisterRequestDto(
    string Email,
    string Password,
    string ConfirmPassword,
    string FullName,
    string PhoneNumber);

    // No token: the new account can sign in only after its email address is verified.
    public record RegisterResponseDto(
        string FullName,
        string Email,
        string Role,
        bool EmailSent);
}