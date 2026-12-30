using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs
{
    public record ShiftCheckInRequest(string Token);

    public record ShiftCheckInResponse(int ShiftId, int SignupId,DateTime CheckInTime,
        decimal HoursCredited, string Message);

    public record ManualCheckInRequest(int VolunteerId);
}