using System.Security.Claims;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;

namespace VolunteerHub.API.Security;

/// <summary>
/// Reads the authenticated caller from the current HTTP request's JWT principal.
/// </summary>
public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public int UserId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;

            if (user?.Identity?.IsAuthenticated != true)
            {
                throw new UnauthorizedException("The caller is not authenticated.");
            }

            var value = user.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out var userId) || userId <= 0)
            {
                throw new UnauthorizedException("Invalid or missing user ID claim.");
            }

            return userId;
        }
    }

    public string Role
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;

            if (user?.Identity?.IsAuthenticated != true)
            {
                throw new UnauthorizedException("The caller is not authenticated.");
            }

            var role = user.FindFirstValue(ClaimTypes.Role);

            if (string.IsNullOrWhiteSpace(role))
            {
                throw new UnauthorizedException("Invalid or missing role claim.");
            }

            return role;
        }
    }
}
