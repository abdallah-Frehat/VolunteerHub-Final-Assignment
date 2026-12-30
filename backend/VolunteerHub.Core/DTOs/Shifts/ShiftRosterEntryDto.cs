namespace VolunteerHub.Core.DTOs.Shifts;

// Staff roster for one shift. VolunteerId is the exact identifier accepted by
// POST /api/shiftqr/{id}/manual-check-in. No contact details are exposed.
public sealed record ShiftRosterEntryDto(
    int SignupId,
    int VolunteerId,
    string FullName,
    string Status,
    DateTime SignedUpAt,
    DateTime? CheckInTime,
    decimal HoursCredited,
    int ShiftId,
    string ShiftTitle,
    DateTime ShiftStartTime,
    DateTime ShiftEndTime);
