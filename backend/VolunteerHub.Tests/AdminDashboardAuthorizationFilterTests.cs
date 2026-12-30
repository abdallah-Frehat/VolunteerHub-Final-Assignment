using System.Security.Claims;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.Server;
using Hangfire.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using VolunteerHub.API.Hangfire;
using Xunit;

namespace VolunteerHub.Tests;

public sealed class AdminDashboardAuthorizationFilterTests
{
    [Fact]
    public void Authorize_ReturnsFalse_WhenUserIsNotAuthenticated()
    {
        var filter = new AdminDashboardAuthorizationFilter();
        var context = CreateDashboardContext(new ClaimsPrincipal(new ClaimsIdentity()));

        var result = filter.Authorize(context);

        Assert.False(result);
    }

    [Theory]
    [InlineData("Volunteer")]
    [InlineData("Coordinator")]
    public void Authorize_ReturnsFalse_WhenUserIsNotAdmin(string role)
    {
        var filter = new AdminDashboardAuthorizationFilter();
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "2"), new Claim(ClaimTypes.Role, role)],
            authenticationType: "Bearer");
        var context = CreateDashboardContext(new ClaimsPrincipal(identity));

        var result = filter.Authorize(context);

        Assert.False(result);
    }

    [Fact]
    public void Authorize_ReturnsTrue_WhenUserIsAdmin()
    {
        var filter = new AdminDashboardAuthorizationFilter();
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, "Admin")],
            authenticationType: "Bearer");
        var context = CreateDashboardContext(new ClaimsPrincipal(identity));

        var result = filter.Authorize(context);

        Assert.True(result);
    }

    private static DashboardContext CreateDashboardContext(ClaimsPrincipal user)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var httpContext = new DefaultHttpContext
        {
            User = user,
            RequestServices = services
        };
        var storage = new TestJobStorage();
        var options = new DashboardOptions();

        return new AspNetCoreDashboardContext(storage, options, httpContext);
    }

    private sealed class TestJobStorage : JobStorage
    {
        public override IMonitoringApi GetMonitoringApi() => throw new NotImplementedException();
        public override IStorageConnection GetConnection() => throw new NotImplementedException();


    }
}