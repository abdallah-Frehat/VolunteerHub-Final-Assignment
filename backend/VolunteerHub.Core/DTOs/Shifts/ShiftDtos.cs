namespace VolunteerHub.Core.DTOs.Shifts;

// The client supplies only schedulable fields. Id, EventId, CoordinatorId and
// QR fields stay server-managed.
public sealed record CreateShiftRequestDto(
    DateTime StartTime,
    DateTime EndTime,
    int Capacity,
    string? Title = null);

public sealed record UpdateShiftRequestDto(
    DateTime StartTime,
    DateTime EndTime,
    int Capacity,
    string? Title = null);

public sealed record ShiftResponseDto(
    int Id,
    int EventId,
    string Title,
    DateTime StartTime,
    DateTime EndTime,
    int Capacity,
    int ApprovedSignups,
    int PlacesLeft);
