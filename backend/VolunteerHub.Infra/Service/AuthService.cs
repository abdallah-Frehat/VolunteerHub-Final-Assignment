using FluentValidation;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Repository;
using static VolunteerHub.Core.DTOs.Auth;

namespace VolunteerHub.Infra.Service
{
    public class AuthService(
        IUserRepositry users,
        IPasswordHasher hasher,
        ITokenService tokenService,
        IRoleRepository roleRepository,
        IValidator<RegisterRequestDto> registerValidator,
        IValidator<LoginRequestDto> loginValidator,
        VerificationEmailSender verification) : IAuthService
    {
        private const int MaxCodeAttempts = 5;
        private static readonly TimeSpan ResendInterval = TimeSpan.FromMinutes(1);

        public async Task<LoginResultDto> LoginAsync(LoginRequestDto dto)
        {
            await loginValidator.ValidateAndThrowAsync(dto);

            var user = await users.GetByEmailAsync(dto.Email);

            if (user is null || !hasher.Verify(dto.Password, user.PasswordHash))
                throw new UnauthorizedException("Invalid email or password");
            if (!user.IsActive)
                throw new ForbiddenException("Account is deactivated");

            if (user.EmailVerifiedAt is null)
                throw new EmailNotVerifiedException();

            var (token, expiresAt) = tokenService.CreateToken(user);

            return new LoginResultDto(
                new LoginResponseDto(token, expiresAt),
                user.Role?.Name);
        }

        public async Task<RegisterResponseDto> RegisterAsync(RegisterRequestDto dto)
        {
            await registerValidator.ValidateAndThrowAsync(dto);

            var existingUser = await users.GetByEmailAsync(dto.Email);
            if (existingUser is not null)
            {
                throw new ConflictException("This email is already registered.");
            }

            var role = await roleRepository.GetByNameAsync(Roles.Volunteer);
            if (role is null)
            {
                throw new NotFoundException("Volunteer role not found");
            }

            var newUser = new User
            {
                FullName = dto.FullName,
                Email = dto.Email.Trim().ToLower(),
                PhoneNumber = dto.PhoneNumber,
                PasswordHash = hasher.Hash(dto.Password),
                RoleId = role.Id,
                Role = role,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            await users.AddAsync(newUser);

            var emailSent = await verification.SendAsync(newUser);

            return new RegisterResponseDto(newUser.FullName, newUser.Email, role.Name, emailSent);
        }

        public async Task VerifyEmailAsync(string? email, string? code)
        {
            var user = string.IsNullOrWhiteSpace(email) ? null : await users.GetByEmailAsync(email.Trim());

            // Sending the form twice is not an error; signing in still needs the password.
            if (user?.EmailVerifiedAt is not null) return;

            if (user?.EmailVerificationCodeHash is null || string.IsNullOrWhiteSpace(code))
                throw new BadRequestException("This code is not correct.");

            if (user.EmailVerificationExpiresAt <= DateTime.UtcNow ||
                !await users.TryUseVerificationAttemptAsync(user.Id, MaxCodeAttempts))
                throw new BadRequestException("This code no longer works. Ask for a new one.");

            if (!hasher.Verify(code.Trim(), user.EmailVerificationCodeHash))
                throw new BadRequestException("This code is not correct.");

            user.EmailVerifiedAt = DateTime.UtcNow;
            user.EmailVerificationCodeHash = null;
            user.EmailVerificationExpiresAt = null;
            await users.UpdateAsync(user);
        }

        /// <summary>
        /// False only when the mail server failed. An unknown or already verified address, and a
        /// request within a minute of the last email, change nothing.
        /// </summary>
        public async Task<bool> ResendVerificationAsync(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return true;

            var user = await users.GetByEmailAsync(email.Trim());
            if (user is not { IsActive: true, EmailVerifiedAt: null }) return true;
            if (DateTime.UtcNow - user.EmailVerificationSentAt < ResendInterval) return true;

            return await verification.SendAsync(user);
        }
    }
}
