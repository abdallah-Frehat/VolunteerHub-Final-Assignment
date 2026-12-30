using Microsoft.Net.Http.Headers;
using VolunteerHub.API.Hangfire;

namespace VolunteerHub.API.Middleware;

/// <summary>
/// Copies the browser-only Hangfire cookie into the Authorization header for dashboard
/// requests only. JWT Bearer validation still performs the real authentication.
/// </summary>
public sealed class HangfireCookieToBearerMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Request.Path.StartsWithSegments(AdminDashboardCookie.Path) &&
            !context.Request.Headers.ContainsKey(HeaderNames.Authorization) &&
            context.Request.Cookies.TryGetValue(AdminDashboardCookie.Name, out var token) &&
            !string.IsNullOrWhiteSpace(token))
        {
            context.Request.Headers.Authorization = $"Bearer {token}";
        }

        await next(context);
    }
}

public static class HangfireCookieToBearerMiddlewareExtensions
{
    public static IApplicationBuilder UseHangfireCookieToBearer(this IApplicationBuilder app)
        => app.UseMiddleware<HangfireCookieToBearerMiddleware>();
}
