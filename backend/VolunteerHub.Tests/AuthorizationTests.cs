using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Tests;

public sealed class AuthorizationTests : IAsyncLifetime
{
    private WebApplication? _app;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

        builder.Services.AddVolunteerHubAuthorization();

        var app = builder.Build();

        app.UseExceptionHandling();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet("/public", () => Results.Ok(new { ok = true }));
        app.MapGet("/admin", () => Results.Ok(new { ok = true }))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        app.MapGet("/volunteer", () => Results.Ok(new { ok = true }))
            .RequireAuthorization(AuthorizationPolicies.VolunteerOnly);
        app.MapGet("/staff", () => Results.Ok(new { ok = true }))
            .RequireAuthorization(AuthorizationPolicies.EventStaff);
        app.MapGet("/authenticated", () => Results.Ok(new { ok = true }))
            .RequireAuthorization(AuthorizationPolicies.AuthenticatedUser);

        await app.StartAsync();

        _app = app;
        _client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();

        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    [Fact]
    public void Matrix_CoversAllBriefOperationsWithExpectedRoles()
    {
        Assert.Equal(11, RoleAuthorizationMatrix.Operations.Count);

        var browse = Operation(AuthorizationOperations.BrowsePublishedEvents);
        Assert.Null(browse.PolicyName);
        Assert.Equal("Yes", browse.AnonymousAccess);
        Assert.Equal([Roles.Admin, Roles.Coordinator, Roles.Volunteer], browse.AllowedRoles);

        var signup = Operation(AuthorizationOperations.SignUpOrCancelOwnSignup);
        Assert.Equal(AuthorizationPolicies.VolunteerOnly, signup.PolicyName);
        Assert.Equal([Roles.Volunteer], signup.AllowedRoles);
        Assert.Equal("No", signup.AnonymousAccess);

        var events = Operation(AuthorizationOperations.ManageEventsAndShifts);
        Assert.Equal(AuthorizationPolicies.EventStaff, events.PolicyName);
        Assert.True(events.RequiresOwnership);
        Assert.Equal([Roles.Coordinator, Roles.Admin], events.AllowedRoles);

        var skills = Operation(AuthorizationOperations.ManageSkills);
        Assert.Equal(AuthorizationPolicies.AdminOnly, skills.PolicyName);
        Assert.Equal([Roles.Admin], skills.AllowedRoles);
    }

    [Fact]
    public void Policies_AreRegisteredWithExpectedRoles()
    {
        var services = new ServiceCollection();
        services.AddVolunteerHubAuthorization();

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        foreach (var (policyName, expectedRoles) in RoleAuthorizationMatrix.RolesByPolicy)
        {
            var policy = options.GetPolicy(policyName);
            Assert.NotNull(policy);

            var requirement = Assert.Single(policy.Requirements.OfType<RolesAuthorizationRequirement>());
            Assert.Equal(
                expectedRoles.OrderBy(r => r),
                requirement.AllowedRoles.OrderBy(r => r));
        }
    }

    [Fact]
    public void Controllers_DoNotUseHardcodedAuthorizeRoles()
    {
        var controllerTypes = typeof(AuthController).Assembly
            .GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .ToList();

        var attributes = controllerTypes
            .SelectMany(type => type.GetCustomAttributes<AuthorizeAttribute>(inherit: true))
            .Concat(controllerTypes
                .SelectMany(type => type.GetMethods())
                .SelectMany(method => method.GetCustomAttributes<AuthorizeAttribute>(inherit: true)))
            .ToList();

        Assert.NotEmpty(attributes);
        Assert.All(attributes, attribute => Assert.True(string.IsNullOrWhiteSpace(attribute.Roles)));
    }

    [Fact]
    public void AuthEndpoints_RemainAnonymous()
    {
        Assert.NotNull(typeof(AuthController).GetMethod(nameof(AuthController.Login))!
            .GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.NotNull(typeof(AuthController).GetMethod(nameof(AuthController.Register))!
            .GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.NotNull(typeof(AuthController).GetMethod(nameof(AuthController.Logout))!
            .GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public async Task PublicEndpoint_AllowsAnonymousRequest()
    {
        var response = await SendGetAsync("/public");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutAuthentication_Returns401FromGlobalHandler()
    {
        var response = await SendGetAsync("/admin");

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
    }

    [Theory]
    [InlineData(Roles.Volunteer)]
    [InlineData(Roles.Coordinator)]
    public async Task AdminOnlyEndpoint_WithWrongRole_Returns403FromGlobalHandler(string role)
    {
        var response = await SendGetAsync("/admin", role);

        await AssertM20ResponseAsync(response, 403, "Forbidden");
    }

    [Fact]
    public async Task AdminOnlyEndpoint_WithAdminRole_Succeeds()
    {
        var response = await SendGetAsync("/admin", Roles.Admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(Roles.Admin)]
    [InlineData(Roles.Coordinator)]
    public async Task VolunteerOnlyEndpoint_WithWrongRole_Returns403(string role)
    {
        var response = await SendGetAsync("/volunteer", role);

        await AssertM20ResponseAsync(response, 403, "Forbidden");
    }

    [Fact]
    public async Task VolunteerOnlyEndpoint_WithVolunteerRole_Succeeds()
    {
        var response = await SendGetAsync("/volunteer", Roles.Volunteer);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(Roles.Admin)]
    [InlineData(Roles.Coordinator)]
    public async Task EventStaffEndpoint_AllowsAdminAndCoordinator(string role)
    {
        var response = await SendGetAsync("/staff", role);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task EventStaffEndpoint_RejectsVolunteer()
    {
        var response = await SendGetAsync("/staff", Roles.Volunteer);

        await AssertM20ResponseAsync(response, 403, "Forbidden");
    }

    [Theory]
    [InlineData(Roles.Admin)]
    [InlineData(Roles.Coordinator)]
    [InlineData(Roles.Volunteer)]
    public async Task AuthenticatedEndpoint_AllowsAllThreeRoles(string role)
    {
        var response = await SendGetAsync("/authenticated", role);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendGetAsync(string path, string? role = null, int userId = 7)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        if (role is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Test-Role", role);
            request.Headers.TryAddWithoutValidation("X-Test-User-Id", userId.ToString());
        }

        return await _client!.SendAsync(request);
    }

    private static async Task AssertM20ResponseAsync(HttpResponseMessage response, int statusCode, string title)
    {
        Assert.Equal(statusCode, (int)response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(statusCode, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.Equal(title, json.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("message").GetString()));
    }

    private static OperationAuthorization Operation(string operation) =>
        Assert.Single(RoleAuthorizationMatrix.Operations, item => item.Operation == operation);

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers["X-Test-Role"].ToString();

            if (string.IsNullOrWhiteSpace(role))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var rawUserId = Request.Headers["X-Test-User-Id"].ToString();
            var userId = int.TryParse(rawUserId, out var parsed) ? parsed : 7;

            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            ], "Test");

            var principal = new ClaimsPrincipal(identity);

            return Task.FromResult(
                AuthenticateResult.Success(new AuthenticationTicket(principal, "Test")));
        }
    }
}
