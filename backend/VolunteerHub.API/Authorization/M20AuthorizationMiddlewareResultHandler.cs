using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using VolunteerHub.Core.Exceptions;

namespace VolunteerHub.API.Authorization;


// Converts framework authorization failures into M20/M47 domain exceptions so
// that 401 and 403 responses are produced by the global exception middleware.

public sealed class M20AuthorizationMiddlewareResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            throw new UnauthorizedException("Authentication is required to access this resource.");
        }

        if (authorizeResult.Forbidden)
        {
            throw new ForbiddenException("You do not have permission to perform this operation.");
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }
}
