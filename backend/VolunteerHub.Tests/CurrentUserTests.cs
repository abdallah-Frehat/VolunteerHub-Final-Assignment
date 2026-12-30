using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using VolunteerHub.API.Security;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;

namespace VolunteerHub.Tests;

public sealed class CurrentUserTests
{
    [Fact]
    public void CurrentUser_ReadsUserIdAndRoleFromJwtClaims()
    {
        var currentUser = CreateCurrentUser(
            new Claim(ClaimTypes.NameIdentifier, "42"),
            new Claim(ClaimTypes.Role, Roles.Coordinator));

        Assert.Equal(42, currentUser.UserId);
        Assert.Equal(Roles.Coordinator, currentUser.Role);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-number")]
    public void CurrentUser_RejectsMissingOrMalformedUserIdClaim(string? claimValue)
    {
        var currentUser = CreateCurrentUser(BuildClaims(claimValue, Roles.Coordinator));

        Assert.Throws<UnauthorizedException>(() => currentUser.UserId);
    }

    [Fact]
    public void CurrentUser_RejectsMissingRoleClaim()
    {
        var currentUser = CreateCurrentUser(
            new Claim(ClaimTypes.NameIdentifier, "42"));

        Assert.Throws<UnauthorizedException>(() => currentUser.Role);
    }

    [Fact]
    public void CurrentUser_RejectsMissingHttpContext()
    {
        var currentUser = new CurrentUser(new HttpContextAccessor());

        Assert.Throws<UnauthorizedException>(() => currentUser.UserId);
        Assert.Throws<UnauthorizedException>(() => currentUser.Role);
    }

    [Fact]
    public void CurrentUser_RejectsUnauthenticatedIdentityWithValidClaims()
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "42"),
                    new Claim(ClaimTypes.Role, Roles.Coordinator)
                ]))
            }
        };
        var currentUser = new CurrentUser(accessor);

        Assert.Throws<UnauthorizedException>(() => currentUser.UserId);
        Assert.Throws<UnauthorizedException>(() => currentUser.Role);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void CurrentUser_RejectsNonPositiveUserIdClaim(string claimValue)
    {
        var currentUser = CreateCurrentUser(
            new Claim(ClaimTypes.NameIdentifier, claimValue),
            new Claim(ClaimTypes.Role, Roles.Coordinator));

        Assert.Throws<UnauthorizedException>(() => currentUser.UserId);
    }

    private static ICurrentUser CreateCurrentUser(params Claim[] claims)
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
            }
        };

        return new CurrentUser(accessor);
    }

    private static Claim[] BuildClaims(string? userId, string? role)
    {
        var claims = new List<Claim>();

        if (userId is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        }

        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        return [.. claims];
    }
}
