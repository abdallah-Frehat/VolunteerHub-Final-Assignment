using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs.VolunteerProfiles
{
    public  record AttendedShiftHistoryItemDto(
     int ShiftSignupId,
     int ShiftId,
     string ShiftTitle,
     int EventId,
     string EventTitle,
     DateTime ShiftStartTime,
     DateTime ShiftEndTime,
     DateTime? CheckInTime,
     decimal HoursCredited,
     string Status);

    public  record VolunteerHoursHistoryResponseDto(
        decimal TotalCreditedHours,
        int AttendedShiftsCount,
        IReadOnlyList<AttendedShiftHistoryItemDto> AttendedShifts);
}
