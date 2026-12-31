namespace VolunteerHub.Core.DTOs
{

    public sealed record ForgotPasswordRequestDto(string Email);

    public sealed record ResetPasswordRequestDto(string Token, string Password, string ConfirmPassword);

    public sealed record MessageResponseDto(string Message);
}