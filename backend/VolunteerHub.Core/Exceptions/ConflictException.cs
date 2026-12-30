namespace VolunteerHub.Core.Exceptions;

public sealed class ConflictException(string message)
    : DomainException(409, "Conflict", message);
