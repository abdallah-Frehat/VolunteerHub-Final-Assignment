namespace VolunteerHub.Core.Security;

/// <summary>
/// Identity of the authenticated caller, taken from trusted JWT claims.
/// Implementations must never read identity from route, query string or body.
/// </summary>
public interface ICurrentUser
{
    int UserId { get; }

    string Role { get; }
}
