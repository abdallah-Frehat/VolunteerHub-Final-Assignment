namespace VolunteerHub.Core.Exceptions;

/// <summary>The password is right, but the address is not confirmed. Clients recognise it by its title.</summary>
public sealed class EmailNotVerifiedException()
    : DomainException(403, "Email Not Verified", "Confirm your email address before you sign in.");
