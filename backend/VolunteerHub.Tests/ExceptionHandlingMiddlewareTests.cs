using System.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.Exceptions;

namespace VolunteerHub.Tests;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task BadRequestException_Returns400AndMessage() =>
        await AssertResponseAsync(
            new BadRequestException("Invalid request"),
            400,
            "Bad Request",
            "Invalid request");

    [Fact]
    public async Task UnauthorizedException_Returns401AndMessage() =>
        await AssertResponseAsync(
            new UnauthorizedException("Invalid Email Or Password"),
            401,
            "Unauthorized",
            "Invalid Email Or Password");

    [Fact]
    public async Task HttpErrorException_Returns403AndMessage() =>
        await AssertResponseAsync(
            new HttpErrorException(403, "Forbidden", "Access denied"),
            403,
            "Forbidden",
            "Access denied");

    [Fact]
    public async Task ForbiddenException_Returns403AndMessage() =>
        await AssertResponseAsync(
            new ForbiddenException("You do not have access to this resource."),
            403,
            "Forbidden",
            "You do not have access to this resource.");

    [Theory]
    [InlineData(200)]
    [InlineData(302)]
    [InlineData(500)]
    public void HttpErrorException_RejectsUnsupportedStatusCodes(int statusCode)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => new HttpErrorException(statusCode, "Unsupported", "Something went wrong"));

        Assert.Equal("statusCode", exception.ParamName);
    }

    [Fact]
    public async Task NotFoundException_Returns404AndMessage() =>
        await AssertResponseAsync(
            new NotFoundException("Event not found"),
            404,
            "Not Found",
            "Event not found");

    [Fact]
    public async Task ConflictException_Returns409AndMessage() =>
        await AssertResponseAsync(
            new ConflictException("Email already exists"),
            409,
            "Conflict",
            "Email already exists");

    [Fact]
    public async Task UnexpectedException_Returns500WithGenericMessage() =>
        await AssertInternalServerErrorAsync(
            new Exception("SENSITIVE-DATABASE-DETAIL"),
            "SENSITIVE-DATABASE-DETAIL");

    [Fact]
    public async Task UnauthorizedAccessException_IsNotMappedTo401() =>
        await AssertInternalServerErrorAsync(
            new UnauthorizedAccessException("framework-unauthorized-detail"),
            "framework-unauthorized-detail");

    [Fact]
    public async Task SecurityException_IsNotMappedTo403() =>
        await AssertInternalServerErrorAsync(
            new SecurityException("framework-security-detail"),
            "framework-security-detail");

    [Fact]
    public async Task ArgumentException_IsNotMappedTo400() =>
        await AssertInternalServerErrorAsync(
            new ArgumentException("framework-argument-detail"),
            "framework-argument-detail");

    [Fact]
    public async Task KeyNotFoundException_IsNotMappedTo404() =>
        await AssertInternalServerErrorAsync(
            new KeyNotFoundException("framework-key-detail"),
            "framework-key-detail");

    [Fact]
    public async Task DomainExceptionWithUnsupportedStatusCode_ReturnsGeneric500() =>
        await AssertInternalServerErrorAsync(
            new UnsupportedStatusDomainException(200, "OK", "Something went wrong"),
            "OK",
            "Something went wrong");

    [Fact]
    public async Task ResponseStarted_ReThrowsOriginalException()
    {
        var exception = new BadRequestException("Invalid request");
        var context = new DefaultHttpContext();
        var responseFeature = new StartedResponseFeature();
        context.Features.Set<IHttpResponseFeature>(responseFeature);

        var body = new MemoryStream();
        responseFeature.Body = body;
        context.Response.Body = body;

        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(exception),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        var thrown = await Assert.ThrowsAsync<BadRequestException>(
            () => middleware.InvokeAsync(context));

        Assert.Same(exception, thrown);
        Assert.Equal(200, context.Response.StatusCode);
        Assert.Empty(body.ToArray());
    }

    private static async Task AssertResponseAsync(
        Exception exception,
        int expectedStatusCode,
        string expectedTitle,
        string expectedMessage)
    {
        var (statusCode, body) = await InvokeAsync(exception);

        Assert.Equal(expectedStatusCode, statusCode);

        using var json = JsonDocument.Parse(body);
        Assert.Equal(expectedStatusCode, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.Equal(expectedTitle, json.RootElement.GetProperty("title").GetString());
        Assert.Equal(expectedMessage, json.RootElement.GetProperty("message").GetString());
    }

    private static async Task AssertInternalServerErrorAsync(
        Exception exception,
        params string[] internalDetails)
    {
        var (statusCode, body) = await InvokeAsync(exception);

        Assert.Equal(500, statusCode);

        using var json = JsonDocument.Parse(body);
        Assert.Equal(500, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.Equal("Internal Server Error", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("An unexpected error occurred.", json.RootElement.GetProperty("message").GetString());

        foreach (var detail in internalDetails)
        {
            Assert.DoesNotContain(detail, body);
        }
    }

    private static async Task<(int StatusCode, string Body)> InvokeAsync(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/test";
        context.Response.Body = new MemoryStream();

        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(exception),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();

        return (context.Response.StatusCode, body);
    }

    private sealed class UnsupportedStatusDomainException(int statusCode, string title, string message)
        : DomainException(statusCode, title, message);

    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;

        public string? ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public Stream Body { get; set; } = Stream.Null;

        public bool HasStarted => true;

        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }
}
