using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs
{
    public class Auth
    {
        public record LoginRequestDto(string Email, string Password);
        public record LoginResponseDto(string Token, DateTime ExpiresAt);

        // Internal result used by the API layer to decide whether an Admin dashboard
        // cookie should be issued. It is not returned from the login endpoint.
        public sealed record LoginResultDto(LoginResponseDto Response, string? Role);
    }
}
