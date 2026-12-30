using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Hangfire;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Service;
using static VolunteerHub.Core.DTOs.Auth;

namespace VolunteerHub.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController(
        IAuthService authService,
        IAdminDashboardCookieService hangfireCookieService) : ControllerBase
    {
        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<ActionResult<LoginResponseDto>> Login(LoginRequestDto loginRequestDto)
        {
            var result = await authService.LoginAsync(loginRequestDto);

            // Admin-only browser cookie for /hangfire. Normal Bearer clients are unchanged.
            hangfireCookieService.ApplyLogin(result.Response, result.Role);

            return Ok(result.Response);
        }

        [HttpPost("register")]
        [AllowAnonymous]
        public async Task<ActionResult<RegisterResponseDto>> Register(RegisterRequestDto registerDto)
        {
            var result = await authService.RegisterAsync(registerDto);
            return Ok(result);
        }

        [HttpPost("verify-email")]
        [AllowAnonymous]
        public async Task<IActionResult> VerifyEmail(VerifyEmailRequestDto request)
        {
            await authService.VerifyEmailAsync(request.Email, request.Code);
            return NoContent();
        }

        [HttpPost("resend-verification")]
        [AllowAnonymous]
        public async Task<ActionResult<ResendVerificationResponseDto>> ResendVerification(ResendVerificationRequestDto request)
            => Ok(new ResendVerificationResponseDto(await authService.ResendVerificationAsync(request.Email)));

        [HttpPost("logout")]
        [AllowAnonymous]
        public IActionResult Logout()
        {
            // Browser-only cleanup. This does not revoke already-issued JWTs elsewhere.
            hangfireCookieService.Clear();
            return NoContent();
        }
    }
}
