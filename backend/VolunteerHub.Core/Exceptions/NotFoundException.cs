namespace VolunteerHub.Core.Exceptions;

public sealed class NotFoundException(string message)
    : DomainException(404, "Not Found", message);
