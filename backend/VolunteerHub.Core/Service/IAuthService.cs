using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.DTOs;
using static VolunteerHub.Core.DTOs.Auth;

namespace VolunteerHub.Core.Service
{
   
        public interface IAuthService
        {
            Task<LoginResultDto> LoginAsync(LoginRequestDto dto);
            Task<RegisterResponseDto> RegisterAsync(RegisterRequestDto registerDto);
            Task VerifyEmailAsync(string? email, string? code);
            Task<bool> ResendVerificationAsync(string? email);
        }
    }

