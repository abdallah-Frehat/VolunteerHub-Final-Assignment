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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.DTOs.Skills;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Storage;

namespace VolunteerHub.Tests;

/// <summary>
/// Real HTTP pipeline tests with a test authentication scheme and a fake
/// service. No database, JWT signing key, or external storage is used.
/// </summary>
public sealed class VolunteerSkillAuthorizationTests : IAsyncLifetime
{
    private const int CallerId = 7;

    private readonly RecordingProfileService _profileService = new();
    private WebApplication? _app;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

        builder.Services.AddSingleton<ICurrentUser>(new FixedCurrentUser(CallerId));
        builder.Services.AddSingleton<IVolunteerProfileService>(_profileService);

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(VolunteerProfileController).Assembly);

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
    public async Task UnauthenticatedSelection_Returns401FromGlobalHandler()
    {
        var response = await SendAsync(
            HttpMethod.Put,
            "/api/volunteers/me/profile/skills",
            body: new { skillIds = new[] { 1 } });

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
        Assert.Empty(_profileService.ReplacementUserIds);
    }

    [Theory]
    [InlineData(Roles.Coordinator)]
    [InlineData(Roles.Admin)]
    public async Task NonVolunteerSelection_Returns403FromGlobalHandler(string role)
    {
        var response = await SendAsync(
            HttpMethod.Put,
            "/api/volunteers/me/profile/skills",
            role,
            new { skillIds = new[] { 1 } });

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.Empty(_profileService.ReplacementUserIds);
    }

    [Fact]
    public async Task Volunteer_CanSelectOwnSkills()
    {
        var response = await SendAsync(
            HttpMethod.Put,
            "/api/volunteers/me/profile/skills",
            Roles.Volunteer,
            new { skillIds = new[] { 1, 3 } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([CallerId], _profileService.ReplacementUserIds);
        Assert.Equal([1, 3], _profileService.RequestedSkillIds.Single());
    }

    [Fact]
    public async Task ClientSuppliedTargetIds_AreIgnored()
    {
        var response = await SendAsync(
            HttpMethod.Put,
            "/api/volunteers/me/profile/skills",
            Roles.Volunteer,
            new
            {
                skillIds = new[] { 1 },
                userId = 999,
                volunteerId = 999,
                volunteerProfileId = 999
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([CallerId], _profileService.ReplacementUserIds);
    }

    [Fact]
    public async Task ExistingProfileReadAndUpdate_RemainAvailableToAdmin()
    {
        var getResponse = await SendAsync(
            HttpMethod.Get,
            "/api/volunteers/me/profile",
            Roles.Admin);
        var putResponse = await SendAsync(
            HttpMethod.Put,
            "/api/volunteers/me/profile",
            Roles.Admin,
            new { city = "Amman", dateOfBirth = (string?)null, bio = "Admin-owned profile" });

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, putResponse.StatusCode);
        Assert.Contains("get", _profileService.Calls);
        Assert.Contains("update", _profileService.Calls);
    }

    [Fact]
    public void VolunteerProfileController_UsesExpectedCentralPolicies()
    {
        var controllerPolicy = typeof(VolunteerProfileController)
            .GetCustomAttribute<AuthorizeAttribute>()!;
        var selectionPolicy = typeof(VolunteerProfileController)
            .GetMethod(nameof(VolunteerProfileController.SelectMySkills))!
            .GetCustomAttribute<AuthorizeAttribute>()!;

        Assert.Equal(AuthorizationPolicies.AuthenticatedUser, controllerPolicy.Policy);
        Assert.Equal(AuthorizationPolicies.VolunteerOnly, selectionPolicy.Policy);

        Assert.DoesNotContain(
            typeof(SelectVolunteerSkillsRequestDto).GetProperties().Select(property => property.Name),
            name => name is "UserId" or "VolunteerId" or "VolunteerProfileId" or "Id");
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

    private sealed class FixedCurrentUser(int userId) : ICurrentUser
    {
        public int UserId => userId;
        public string Role => Roles.Volunteer;
    }

    private sealed class RecordingProfileService : IVolunteerProfileService
    {
        public List<string> Calls { get; } = [];
        public List<int> ReplacementUserIds { get; } = [];
        public List<IReadOnlyList<int>?> RequestedSkillIds { get; } = [];

        public Task<VolunteerProfileResponseDto> GetMyProfileAsync(int userId)
        {
            Calls.Add("get");
            return Task.FromResult(EmptyResponse());
        }

        public Task<VolunteerProfileResponseDto> UpdateMyProfileAsync(
            int userId,
            UpdateVolunteerProfileDto dto)
        {
            Calls.Add("update");
            return Task.FromResult(EmptyResponse());
        }

        public Task<VolunteerProfileResponseDto> ReplaceSkillsAsync(
            int userId,
            SelectVolunteerSkillsRequestDto dto)
        {
            Calls.Add("replaceSkills");
            ReplacementUserIds.Add(userId);
            RequestedSkillIds.Add(dto.SkillIds);
            return Task.FromResult(EmptyResponse());
        }

        public Task<ProfilePhotoResponseDto> UploadMyPhotoAsync(
            int userId,
            Stream content,
            ProfilePhotoUploadDto photo) =>
            Task.FromResult(new ProfilePhotoResponseDto("/images/test.png"));

        public Task<VolunteerHoursHistoryResponseDto> GetMyHoursAndHistoryAsync(int userId)
        {
            Calls.Add("history");
            return Task.FromResult(
                new VolunteerHoursHistoryResponseDto(0m, 0, []));
        }

        private static VolunteerProfileResponseDto EmptyResponse() =>
            new(1,3, null, null, null, 0, null);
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
                new Claim(ClaimTypes.NameIdentifier, CallerId.ToString()),
                new Claim(ClaimTypes.Role, role)
            ], "Test");

            return Task.FromResult(
                AuthenticateResult.Success(
                    new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }
}