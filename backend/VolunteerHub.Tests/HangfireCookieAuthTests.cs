using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Hangfire;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Service;
using static VolunteerHub.Core.DTOs.Auth;

namespace VolunteerHub.Tests;

public sealed class AdminLoginCookieTests
{
    private const string Token = "test-jwt-value";
    private static readonly DateTime ExpiresAt = DateTime.UtcNow.AddHours(1);

    [Fact]
    public async Task AdminLogin_IssuesSecureHttpOnlyHangfireCookieAndKeepsResponse()
    {
        var (controller, context, _) = CreateController(Roles.Admin);

        var actionResult = await controller.Login(new LoginRequestDto("admin@volunteerhub.com", "password"));

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<LoginResponseDto>(ok.Value);
        Assert.Equal(Token, body.Token);
        Assert.Equal(ExpiresAt, body.ExpiresAt);

        var cookie = ParseSingleCookie(context);
        var cookieName = cookie.Name.ToString();
        Assert.Equal(AdminDashboardCookie.Name, cookieName);
        Assert.Equal(Token, cookie.Value.ToString());
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        // ASP.NET Core omits the default Lax value from the Set-Cookie header text,
        // but the parsed cookie still reports the effective Lax policy.
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
        Assert.Equal(AdminDashboardCookie.Path, cookie.Path.ToString());
        Assert.NotNull(cookie.Expires);
        Assert.InRange(cookie.Expires!.Value.UtcDateTime, ExpiresAt.AddSeconds(-2), ExpiresAt.AddSeconds(2));
    }

    [Theory]
    [InlineData(Roles.Volunteer)]
    [InlineData(Roles.Coordinator)]
    public async Task NonAdminLogin_ClearsExistingAdminCookie(string role)
    {
        var (controller, context, _) = CreateController(role);

        var actionResult = await controller.Login(new LoginRequestDto("user@volunteerhub.com", "password"));

        Assert.IsType<OkObjectResult>(actionResult.Result);
        var cookie = ParseSingleCookie(context);
        var cookieName = cookie.Name.ToString();
        Assert.Equal(AdminDashboardCookie.Name, cookieName);
        Assert.Equal(AdminDashboardCookie.Path, cookie.Path.ToString());
        Assert.True(string.IsNullOrEmpty(cookie.Value.ToString()));
        Assert.NotNull(cookie.Expires);
        Assert.True(cookie.Expires!.Value.UtcDateTime <= DateTimeOffset.UtcNow.AddMinutes(-1).UtcDateTime);
    }

    [Fact]
    public async Task Logout_ClearsHangfireCookie()
    {
        var (controller, context, _) = CreateController(Roles.Admin);

        var result = controller.Logout();

        Assert.IsType<NoContentResult>(result);
        var cookie = ParseSingleCookie(context);
        var cookieName = cookie.Name.ToString();
        Assert.Equal(AdminDashboardCookie.Name, cookieName);
        Assert.Equal(AdminDashboardCookie.Path, cookie.Path.ToString());
        Assert.NotNull(cookie.Expires);
        Assert.True(cookie.Expires!.Value.UtcDateTime <= DateTimeOffset.UtcNow.AddMinutes(-1).UtcDateTime);
    }

    private static (AuthController Controller, DefaultHttpContext Context, StubAuthService AuthService) CreateController(
        string role)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";

        var cookieService = new AdminDashboardCookieService(
            new HttpContextAccessor { HttpContext = context });

        var authService = new StubAuthService(
            new LoginResultDto(new LoginResponseDto(Token, ExpiresAt), role));

        var controller = new AuthController(authService, cookieService)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };

        return (controller, context, authService);
    }

    private static SetCookieHeaderValue ParseSingleCookie(DefaultHttpContext context)
    {
        var rawHeader = Assert.Single(context.Response.Headers.SetCookie)!;
        var parsed = SetCookieHeaderValue.Parse(rawHeader);
        Assert.NotNull(parsed);
        return parsed!;
    }

    private sealed class StubAuthService(LoginResultDto result) : IAuthService
    {
        public Task<LoginResultDto> LoginAsync(LoginRequestDto dto) => Task.FromResult(result);

        public Task<RegisterResponseDto> RegisterAsync(RegisterRequestDto registerDto)
            => throw new NotImplementedException();

        public Task VerifyEmailAsync(string? email, string? code) => throw new NotImplementedException();

        public Task<bool> ResendVerificationAsync(string? email) => throw new NotImplementedException();
    }
}

public sealed class HangfireCookieToBearerMiddlewareTests
{
    [Fact]
    public async Task ValidHangfireCookie_IsForwardedAsBearerToken()
    {
        string? forwardedHeader = null;
        var middleware = new HangfireCookieToBearerMiddleware(context =>
        {
            forwardedHeader = context.Request.Headers[HeaderNames.Authorization].ToString();
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        context.Request.Path = "/hangfire";
        context.Request.Headers.Cookie = "hf_token=cookie-token";

        await middleware.InvokeAsync(context);

        Assert.Equal("Bearer cookie-token", forwardedHeader);
    }

    [Fact]
    public async Task NormalApiRequest_IsUnaffectedByHangfireCookie()
    {
        var headerWasAdded = false;
        var middleware = new HangfireCookieToBearerMiddleware(context =>
        {
            headerWasAdded = context.Request.Headers.ContainsKey(HeaderNames.Authorization);
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        context.Request.Path = "/api/Auth/login";
        context.Request.Headers.Cookie = "hf_token=cookie-token";

        await middleware.InvokeAsync(context);

        Assert.False(headerWasAdded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task MissingOrEmptyCookie_DoesNotCreateAuthorizationHeader(string? cookieHeader)
    {
        var headerWasAdded = false;
        var middleware = new HangfireCookieToBearerMiddleware(context =>
        {
            headerWasAdded = context.Request.Headers.ContainsKey(HeaderNames.Authorization);
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        context.Request.Path = "/hangfire";
        if (cookieHeader is not null)
        {
            context.Request.Headers.Cookie = cookieHeader;
        }

        await middleware.InvokeAsync(context);

        Assert.False(headerWasAdded);
    }

    [Fact]
    public async Task ExistingAuthorizationHeader_IsNotOverwritten()
    {
        string? forwardedHeader = null;
        var middleware = new HangfireCookieToBearerMiddleware(context =>
        {
            forwardedHeader = context.Request.Headers[HeaderNames.Authorization].ToString();
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        context.Request.Path = "/hangfire";
        context.Request.Headers[HeaderNames.Authorization] = "Bearer existing-token";
        context.Request.Headers.Cookie = "hf_token=cookie-token";

        await middleware.InvokeAsync(context);

        Assert.Equal("Bearer existing-token", forwardedHeader);
    }
}

public sealed class HangfireDashboardAuthenticationTests : IAsyncLifetime
{
    private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

    private WebApplication? _app;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = SigningKey,
                    RoleClaimType = ClaimTypes.Role,
                    ClockSkew = TimeSpan.Zero
                };
            });

        var app = builder.Build();

        app.UseHangfireCookieToBearer();
        app.UseAuthentication();

        app.MapGet("/hangfire/auth-check", (HttpContext context) =>
        {
            var storage = new TestJobStorage();
            var dashboardContext = new AspNetCoreDashboardContext(storage, new DashboardOptions(), context);
            var allowed = new AdminDashboardAuthorizationFilter().Authorize(dashboardContext);

            return allowed
                ? Results.Ok(new { allowed = true })
                : Results.Unauthorized();
        });

        app.MapGet("/api/ping", (HttpContext context) =>
            Results.Ok(new
            {
                hasAuthorizationHeader = context.Request.Headers.ContainsKey(HeaderNames.Authorization)
            }));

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
    public async Task AdminCookie_IsAllowed()
    {
        var response = await SendWithCookieAsync("/hangfire/auth-check", CreateToken(Roles.Admin));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(Roles.Volunteer)]
    [InlineData(Roles.Coordinator)]
    public async Task NonAdminCookie_IsRejected(string role)
    {
        var response = await SendWithCookieAsync("/hangfire/auth-check", CreateToken(role));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task MissingCookie_IsRejected()
    {
        var response = await _client!.GetAsync("/hangfire/auth-check");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task InvalidCookie_IsRejected()
    {
        var response = await SendWithCookieAsync("/hangfire/auth-check", "not-a-jwt");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ExpiredCookie_IsRejected()
    {
        var token = CreateToken(Roles.Admin, DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(-1));

        var response = await SendWithCookieAsync("/hangfire/auth-check", token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task NormalApiRequest_DoesNotReceiveBearerHeaderFromHangfireCookie()
    {
        var response = await SendWithCookieAsync("/api/ping", CreateToken(Roles.Admin));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.GetProperty("hasAuthorizationHeader").GetBoolean());
    }

    private Task<HttpResponseMessage> SendWithCookieAsync(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"{AdminDashboardCookie.Name}={token}");
        return _client!.SendAsync(request);
    }

    private static string CreateToken(
        string role,
        DateTime? notBefore = null,
        DateTime? expires = null)
    {
        var token = new JwtSecurityToken(
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, "7"),
                new Claim(ClaimTypes.Role, role)
            ],
            notBefore: notBefore ?? DateTime.UtcNow.AddMinutes(-1),
            expires: expires ?? DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class TestJobStorage : JobStorage
    {
        public override IMonitoringApi GetMonitoringApi() => throw new NotImplementedException();

        public override IStorageConnection GetConnection() => throw new NotImplementedException();
    }
}
