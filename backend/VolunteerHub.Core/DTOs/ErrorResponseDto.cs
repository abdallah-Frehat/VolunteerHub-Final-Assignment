namespace VolunteerHub.Core.DTOs;

public sealed record ErrorResponseDto(
    int StatusCode,
    string Title,
    string Message);
