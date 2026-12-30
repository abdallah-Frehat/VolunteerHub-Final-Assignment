using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Service;


public interface IShiftService
{
    Task<ShiftResponseDto> CreateShiftAsync(int eventId, CreateShiftRequestDto request);
    Task<ShiftResponseDto> UpdateShiftAsync(int shiftId, UpdateShiftRequestDto request);
    //shift signup
    Task<ShiftSignupResponseDto> SignUpAsync(int shiftId, int userId);

    Task<IReadOnlyList<MyShiftItemDto>> GetMyShiftsAsync(int userId, DateTime? from, DateTime? to);

    Task<IReadOnlyList<ShiftSignupResponseDto>> GetPendingSignupsAsync(int eventId);
    Task<IReadOnlyList<ShiftRosterEntryDto>> GetShiftRosterAsync(int shiftId);
    Task<ShiftSignupResponseDto> ApproveSignupAsync(int signupId);
    Task<ShiftSignupResponseDto> RejectSignupAsync(int signupId, string? reason = null);
    Task<ShiftSignupResponseDto> CancelSignupAsync(int signupId, int userId);
}
