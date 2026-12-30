namespace VolunteerHub.Core.DTOs.Shifts;


public sealed record MyShiftItemDto(
    int ShiftSignupId,
    int UserId,
    int ShiftId,
    string ShiftTitle,
    DateTime ShiftStartTime,
    DateTime ShiftEndTime,
    int EventId,
    string EventTitle,
    string EventLocation,
    string EventCity,
    string Status,
    DateTime SignedUpAt,
    string? DecisionReason,
    int Capacity,
    int ApprovedSignups,
    int PlacesLeft,
    // The event's chat group; null until the sign-up is approved.
    string? GroupLink = null);
