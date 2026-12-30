using Hangfire.Dashboard;
using System.Security.Claims;

namespace VolunteerHub.API.Hangfire
{
    public sealed class AdminDashboardAuthorizationFilter : IDashboardAuthorizationFilter
    {
        public bool Authorize(DashboardContext context)
        {
            var httpContext = context.GetHttpContext();
            var user = httpContext.User;

            if (user?.Identity is not { IsAuthenticated: true })
            {
                return false;
            }

            return user.IsInRole("Admin") ||
                   string.Equals(
                       user.FindFirstValue(ClaimTypes.Role),
                       "Admin",
                       StringComparison.OrdinalIgnoreCase);
        }
    }
}