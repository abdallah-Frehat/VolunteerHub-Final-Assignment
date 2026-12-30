namespace VolunteerHub.Core.Exceptions;

public sealed class BadRequestException(string message)
    : DomainException(400, "Bad Request", message);
