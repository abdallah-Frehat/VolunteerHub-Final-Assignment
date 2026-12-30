namespace VolunteerHub.Core.DTOs.Shifts;

// One Published event with sign-ups that still wait for a decision.
public record EventWithPendingSignupsDto(
    int EventId,
    string EventTitle,
    DateTime EventStartDate,
    int PendingSignups);

// One sign-up with what its staff need to decide on it.
public record SignupRequestDto(
    int SignupId,
    string Status,
    DateTime SignedUpAt,
    string? DecisionReason,
    int VolunteerId,
    string VolunteerName,
    string VolunteerEmail,
    List<string> VolunteerSkills,
    int EventId,
    string EventTitle,
    string EventStatus,
    int ShiftId,
    string ShiftTitle,
    DateTime ShiftStartTime,
    DateTime ShiftEndTime,
    int Capacity,
    int PlacesLeft);
