using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs.Shifts
{
    public sealed record ShiftSignupResponseDto(
    int Id,
    int ShiftId,
    int UserId,
    string Status,
    DateTime SignedUpAt,
    string? DecisionReason = null);

    public sealed record RejectSignupRequestDto(string? Reason = null);
}
