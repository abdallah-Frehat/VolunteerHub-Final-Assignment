using VolunteerHub.Core.DTOs;

namespace VolunteerHub.Core.Service
{

    public interface IPasswordResetService
    {
        Task RequestAsync(ForgotPasswordRequestDto dto);
        Task SendLinkAsync(int userId);
        Task ResetAsync(ResetPasswordRequestDto dto);
    }
}