using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Tests;

/// <summary>
/// Verifies the real JWT pipeline. The signing key is generated in memory and
/// is never a production secret.
/// </summary>
public sealed class JwtAuthorizationTests : IAsyncLifetime
{
    private static readonly SymmetricSecurityKey SigningKey =
        new(RandomNumberGenerator.GetBytes(32));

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

        builder.Services.AddVolunteerHubAuthorization();

        var app = builder.Build();

        app.UseExceptionHandling();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet("/protected", () => Results.Ok(new { ok = true }))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        app.MapGet("/public", () => Results.Ok(new { ok = true }));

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
    public async Task MissingToken_ReturnsM20Shaped401()
    {
        var response = await SendProtectedAsync(null);

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
    }

    [Fact]
    public async Task MalformedToken_ReturnsM20Shaped401()
    {
        var response = await SendProtectedAsync("this-is-not-a-jwt");

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
    }

    [Fact]
    public async Task ExpiredToken_ReturnsM20Shaped401()
    {
        var token = CreateToken(
            Roles.Admin,
            DateTime.UtcNow.AddMinutes(-10),
            DateTime.UtcNow.AddMinutes(-1));

        var response = await SendProtectedAsync(token);

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
    }

    [Fact]
    public async Task TokenSignedWithWrongKey_ReturnsM20Shaped401()
    {
        var wrongKey = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        var token = CreateToken(
            Roles.Admin,
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(5),
            wrongKey);

        var response = await SendProtectedAsync(token);

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
    }

    [Fact]
    public async Task ValidTokenWithWrongRole_ReturnsM20Shaped403()
    {
        var token = CreateToken(Roles.Volunteer);

        var response = await SendProtectedAsync(token);

        await AssertM20ResponseAsync(response, 403, "Forbidden");
    }

    [Fact]
    public async Task ValidAdminToken_Succeeds()
    {
        var token = CreateToken(Roles.Admin);

        var response = await SendProtectedAsync(token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PublicEndpoint_RemainsAnonymous()
    {
        var response = await _client!.GetAsync("/public");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendProtectedAsync(string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/protected");

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client!.SendAsync(request);
    }

    private static string CreateToken(
        string role,
        DateTime? notBefore = null,
        DateTime? expires = null,
        SymmetricSecurityKey? signingKey = null)
    {
        var token = new JwtSecurityToken(
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, "7"),
                new Claim(ClaimTypes.Role, role)
            ],
            notBefore: notBefore ?? DateTime.UtcNow.AddMinutes(-1),
            expires: expires ?? DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                signingKey ?? SigningKey,
                SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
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
}
