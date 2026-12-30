using System.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.Exceptions;

namespace VolunteerHub.Tests;

public sealed class ExceptionHandlingIntegrationTests : IAsyncLifetime
{
    private WebApplication? _app;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var app = builder.Build();
        app.UseExceptionHandling();

        app.MapGet("/bad-request", (HttpContext _) => throw new BadRequestException("Invalid request"));
        app.MapGet("/unauthorized", (HttpContext _) => throw new UnauthorizedException("Invalid Email Or Password"));
        app.MapGet("/forbidden", (HttpContext _) => throw new HttpErrorException(403, "Forbidden", "Access denied"));
        app.MapGet("/forbidden-exception", (HttpContext _) =>
            throw new ForbiddenException("You do not have access to this resource."));
        app.MapGet("/not-found", (HttpContext _) => throw new NotFoundException("Event not found"));
        app.MapGet("/conflict", (HttpContext _) => throw new ConflictException("Email already exists"));
        app.MapGet("/unexpected", (HttpContext _) => throw new Exception("SENSITIVE-DATABASE-DETAIL"));

        app.MapGet("/framework-unauthorized", (HttpContext _) =>
            throw new UnauthorizedAccessException("framework-unauthorized-detail"));
        app.MapGet("/framework-security", (HttpContext _) =>
            throw new SecurityException("framework-security-detail"));
        app.MapGet("/framework-argument", (HttpContext _) =>
            throw new ArgumentException("framework-argument-detail"));
        app.MapGet("/framework-key-not-found", (HttpContext _) =>
            throw new KeyNotFoundException("framework-key-detail"));
        app.MapGet("/unsupported-status", (HttpContext _) =>
            throw new UnsupportedStatusDomainException(200, "OK", "unsupported-status-detail"));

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

    [Theory]
    [InlineData("/bad-request", 400, "Bad Request", "Invalid request")]
    [InlineData("/unauthorized", 401, "Unauthorized", "Invalid Email Or Password")]
    [InlineData("/forbidden", 403, "Forbidden", "Access denied")]
    [InlineData("/forbidden-exception", 403, "Forbidden", "You do not have access to this resource.")]
    [InlineData("/not-found", 404, "Not Found", "Event not found")]
    [InlineData("/conflict", 409, "Conflict", "Email already exists")]
    public async Task ThrownException_ReturnsExpectedStatusAndJson(
        string path,
        int expectedStatus,
        string expectedTitle,
        string expectedMessage)
    {
        var response = await _client!.GetAsync(path);

        Assert.Equal(expectedStatus, (int)response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);

        Assert.Equal(expectedStatus, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.Equal(expectedTitle, json.RootElement.GetProperty("title").GetString());
        Assert.Equal(expectedMessage, json.RootElement.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("/unexpected", "SENSITIVE-DATABASE-DETAIL")]
    [InlineData("/framework-unauthorized", "framework-unauthorized-detail")]
    [InlineData("/framework-security", "framework-security-detail")]
    [InlineData("/framework-argument", "framework-argument-detail")]
    [InlineData("/framework-key-not-found", "framework-key-detail")]
    [InlineData("/unsupported-status", "unsupported-status-detail")]
    public async Task FrameworkOrUnexpectedException_Returns500WithoutDetails(
        string path,
        string internalDetail)
    {
        var response = await _client!.GetAsync(path);

        Assert.Equal(500, (int)response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);

        Assert.Equal(500, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.Equal("Internal Server Error", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("An unexpected error occurred.", json.RootElement.GetProperty("message").GetString());
        Assert.DoesNotContain(internalDetail, body);
    }

    private sealed class UnsupportedStatusDomainException(int statusCode, string title, string message)
        : DomainException(statusCode, title, message);
}
