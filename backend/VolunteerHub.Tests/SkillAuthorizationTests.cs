using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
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
using VolunteerHub.Core.DTOs.Skills;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Tests;

public sealed class SkillAuthorizationTests : IAsyncLifetime
{
    private readonly RecordingSkillService _skillService = new();
    private WebApplication? _app;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(SkillsController).Assembly);

        builder.Services.AddSingleton<ISkillService>(_skillService);
        builder.Services.AddVolunteerHubAuthorization();

        var app = builder.Build();

        app.UseExceptionHandling();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();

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
    public async Task UnauthenticatedRead_Returns401FromGlobalHandler()
    {
        var response = await SendAsync(HttpMethod.Get, "/api/skills");

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
    }

    [Fact]
    public async Task UnauthenticatedWrite_Returns401FromGlobalHandler()
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/skills",
            body: new { name = "New Skill" });

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
    }

    [Theory]
    [InlineData(Roles.Volunteer)]
    [InlineData(Roles.Coordinator)]
    [InlineData(Roles.Admin)]
    public async Task AuthenticatedUsers_CanReadSkills(string role)
    {
        var listResponse = await SendAsync(HttpMethod.Get, "/api/skills", role);
        var byIdResponse = await SendAsync(HttpMethod.Get, "/api/skills/1", role);

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byIdResponse.StatusCode);
    }

    [Theory]
    [InlineData(Roles.Volunteer)]
    [InlineData(Roles.Coordinator)]
    public async Task NonAdmin_CannotCreateSkill(string role)
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/skills",
            role,
            new { name = "New Skill" });

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.DoesNotContain(_skillService.Calls, call => call == "create");
    }

    [Theory]
    [InlineData(Roles.Volunteer)]
    [InlineData(Roles.Coordinator)]
    public async Task NonAdmin_CannotUpdateSkill(string role)
    {
        var response = await SendAsync(
            HttpMethod.Put,
            "/api/skills/1",
            role,
            new { name = "Renamed" });

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.DoesNotContain(_skillService.Calls, call => call == "update");
    }

    [Theory]
    [InlineData(Roles.Volunteer)]
    [InlineData(Roles.Coordinator)]
    public async Task NonAdmin_CannotDeleteSkill(string role)
    {
        var response = await SendAsync(HttpMethod.Delete, "/api/skills/1", role);

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.DoesNotContain(_skillService.Calls, call => call == "delete");
    }

    [Fact]
    public async Task Admin_CanCreateUpdateAndDeleteSkills()
    {
        var createResponse = await SendAsync(
            HttpMethod.Post,
            "/api/skills",
            Roles.Admin,
            new { name = "New Skill" });
        var updateResponse = await SendAsync(
            HttpMethod.Put,
            "/api/skills/1",
            Roles.Admin,
            new { name = "Renamed" });
        var deleteResponse = await SendAsync(HttpMethod.Delete, "/api/skills/1", Roles.Admin);

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        Assert.Contains("create", _skillService.Calls);
        Assert.Contains("update", _skillService.Calls);
        Assert.Contains("delete", _skillService.Calls);
    }

    [Fact]
    public void SkillsController_UsesCentralPoliciesForEveryAction()
    {
        Assert.Equal(
            AuthorizationPolicies.AuthenticatedUser,
            GetPolicy(nameof(SkillsController.GetAll)));
        Assert.Equal(
            AuthorizationPolicies.AuthenticatedUser,
            GetPolicy(nameof(SkillsController.GetById)));
        Assert.Equal(
            AuthorizationPolicies.AdminOnly,
            GetPolicy(nameof(SkillsController.Create)));
        Assert.Equal(
            AuthorizationPolicies.AdminOnly,
            GetPolicy(nameof(SkillsController.Update)));
        Assert.Equal(
            AuthorizationPolicies.AdminOnly,
            GetPolicy(nameof(SkillsController.Delete)));

        static string? GetPolicy(string methodName) =>
            typeof(SkillsController)
                .GetMethod(methodName)!
                .GetCustomAttribute<AuthorizeAttribute>()!
                .Policy;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? role = null,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (role is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Test-Role", role);
        }

        if (body is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json");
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

    private sealed class RecordingSkillService : ISkillService
    {
        public List<string> Calls { get; } = [];

        public Task<SkillResponseDto> CreateAsync(CreateSkillRequestDto dto)
        {
            Calls.Add("create");
            return Task.FromResult(new SkillResponseDto(99, dto.Name));
        }

        public Task<IReadOnlyList<SkillResponseDto>> GetAllAsync()
        {
            Calls.Add("getAll");
            return Task.FromResult<IReadOnlyList<SkillResponseDto>>(
                [new SkillResponseDto(1, "First Aid")]);
        }

        public Task<SkillResponseDto> GetByIdAsync(int id)
        {
            Calls.Add("getById");
            return Task.FromResult(new SkillResponseDto(id, "First Aid"));
        }

        public Task<SkillResponseDto> UpdateAsync(int id, UpdateSkillRequestDto dto)
        {
            Calls.Add("update");
            return Task.FromResult(new SkillResponseDto(id, dto.Name));
        }

        public Task DeleteAsync(int id)
        {
            Calls.Add("delete");
            return Task.CompletedTask;
        }
    }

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

            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "7"),
                new Claim(ClaimTypes.Role, role)
            ], "Test");

            return Task.FromResult(
                AuthenticateResult.Success(
                    new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }
}
