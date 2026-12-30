namespace VolunteerHub.Core.Exceptions;

public sealed class UnauthorizedException(string message)
    : DomainException(401, "Unauthorized", message);
