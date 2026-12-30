using Microsoft.AspNetCore.Http;
using VolunteerHub.Core.Entities;
using static VolunteerHub.Core.DTOs.Auth;

namespace VolunteerHub.API.Hangfire;

/// <summary>
/// Sets or clears the browser-only cookie that carries the Admin JWT to the Hangfire dashboard.
/// Clearing this cookie does not revoke the JWT elsewhere.
/// </summary>
public interface IAdminDashboardCookieService
{
    void ApplyLogin(LoginResponseDto response, string? role);
    void Clear();
}

public sealed class AdminDashboardCookieService(IHttpContextAccessor httpContextAccessor)
    : IAdminDashboardCookieService
{
    public void ApplyLogin(LoginResponseDto response, string? role)
    {
        ArgumentNullException.ThrowIfNull(response);

        var context = GetHttpContext();

        if (IsAdmin(role))
        {
            context.Response.Cookies.Append(
                AdminDashboardCookie.Name,
                response.Token,
                CreateCookieOptions(response.ExpiresAt));
            return;
        }

        // A non-Admin login must not retain a cookie issued by a previous Admin login.
        context.Response.Cookies.Delete(
            AdminDashboardCookie.Name,
            CreateClearOptions());
    }

    public void Clear()
    {
        var context = GetHttpContext();

        context.Response.Cookies.Delete(
            AdminDashboardCookie.Name,
            CreateClearOptions());
    }

    private static bool IsAdmin(string? role)
        => string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase);

    private static CookieOptions CreateCookieOptions(DateTime expiresAt)
    {
        var utcExpiresAt = expiresAt.Kind == DateTimeKind.Utc
            ? expiresAt
            : DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc);

        return new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = AdminDashboardCookie.Path,
            Expires = utcExpiresAt
        };
    }

    private static CookieOptions CreateClearOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = AdminDashboardCookie.Path
    };

    private HttpContext GetHttpContext()
        => httpContextAccessor.HttpContext
           ?? throw new InvalidOperationException(
               "An HTTP context is required to set the Hangfire dashboard cookie.");
}
