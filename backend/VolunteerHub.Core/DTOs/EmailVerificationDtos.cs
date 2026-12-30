namespace VolunteerHub.Core.DTOs;

public sealed record VerifyEmailRequestDto(string? Email, string? Code);

public sealed record ResendVerificationRequestDto(string? Email);

/// <summary>False only when the mail server refused or could not be reached.</summary>
public sealed record ResendVerificationResponseDto(bool EmailSent);
