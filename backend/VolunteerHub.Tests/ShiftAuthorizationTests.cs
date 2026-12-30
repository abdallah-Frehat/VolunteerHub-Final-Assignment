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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Tests;

/// <summary>
/// Real HTTP pipeline tests with a test authentication scheme and fake services.
/// They prove the M41 policy assignments on the new endpoints; business rules
/// are covered by ShiftTrackRelationalTests.
/// </summary>
public sealed class ShiftAuthorizationTests : IAsyncLifetime
{
    private readonly RecordingShiftService _shiftService = new();
    private readonly RecordingEventService _eventService = new();
    private WebApplication? _app;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

        builder.Services.AddSingleton<ICurrentUser>(new FixedCurrentUser(7, Roles.Coordinator));
        builder.Services.AddSingleton<IShiftService>(_shiftService);
        builder.Services.AddSingleton<IEventService>(_eventService);

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ShiftsController).Assembly);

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
    public async Task CreateShift_Anonymous_Returns401FromGlobalHandler()
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/10/shifts",
            role: null,
            Body());

        await AssertM20ResponseAsync(response, 401, "Unauthorized");
        Assert.Empty(_shiftService.CreateCalls);
    }

    [Fact]
    public async Task CreateShift_Volunteer_Returns403FromGlobalHandler()
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/10/shifts",
            Roles.Volunteer,
            Body());

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.Empty(_shiftService.CreateCalls);
    }

    [Theory]
    [InlineData(Roles.Coordinator)]
    [InlineData(Roles.Admin)]
    public async Task CreateShift_EventStaff_IsAllowed(string role)
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/10/shifts",
            role,
            Body());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal([10], _shiftService.CreateCalls.Select(call => call.EventId));
    }

    [Fact]
    public async Task CreateShift_ClientSuppliedEventId_IsIgnoredInFavorOfRoute()
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/10/shifts",
            Roles.Coordinator,
            new
            {
                startTime = Future(),
                endTime = Future().AddHours(2),
                capacity = 3,
                eventId = 999,
                coordinatorId = 999,
                id = 999
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(10, Assert.Single(_shiftService.CreateCalls).EventId);
    }

    [Fact]
    public async Task UpdateShift_Volunteer_Returns403()
    {
        var response = await SendAsync(
            HttpMethod.Put,
            "/api/shifts/5",
            Roles.Volunteer,
            Body());

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.Empty(_shiftService.UpdateCalls);
    }

    [Theory]
    [InlineData(Roles.Coordinator)]
    [InlineData(Roles.Admin)]
    public async Task UpdateShift_EventStaff_IsAllowed(string role)
    {
        var response = await SendAsync(
            HttpMethod.Put,
            "/api/shifts/5",
            role,
            Body());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([5], _shiftService.UpdateCalls.Select(call => call.ShiftId));
    }

    [Fact]
    public async Task PublishEvent_Volunteer_Returns403()
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/12/publish",
            Roles.Volunteer);

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.Empty(_eventService.PublishCalls);
    }

    [Theory]
    [InlineData(Roles.Coordinator)]
    [InlineData(Roles.Admin)]
    public async Task PublishEvent_EventStaff_IsAllowed(string role)
    {
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/12/publish",
            role);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([12], _eventService.PublishCalls);
    }

    [Fact]
    public async Task DeleteEvent_Volunteer_Returns403()
    {
        var response = await SendAsync(
            HttpMethod.Delete,
            "/api/events/12",
            Roles.Volunteer);

        await AssertM20ResponseAsync(response, 403, "Forbidden");
        Assert.Empty(_eventService.DeleteCalls);
    }

    [Theory]
    [InlineData(Roles.Coordinator)]
    [InlineData(Roles.Admin)]
    public async Task DeleteEvent_EventStaff_IsAllowed(string role)
    {
        var response = await SendAsync(
            HttpMethod.Delete,
            "/api/events/12",
            role);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([12], _eventService.DeleteCalls);
    }

    [Fact]
    public async Task CreateShift_OutOfRange_Returns400M20()
    {
        _shiftService.CreateException = new BadRequestException(
            "Shift start and end times must fall within the event dates.");

        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/10/shifts",
            Roles.Coordinator,
            Body());

        await AssertM20ResponseAsync(response, 400, "Bad Request");
    }

    [Fact]
    public async Task UpdateShift_MissingShift_Returns404M20()
    {
        _shiftService.UpdateException = new NotFoundException("Shift 5 was not found.");

        var response = await SendAsync(
            HttpMethod.Put,
            "/api/shifts/5",
            Roles.Coordinator,
            Body());

        await AssertM20ResponseAsync(response, 404, "Not Found");
    }

    [Fact]
    public async Task PublishEvent_WithoutShifts_Returns400M20()
    {
        _eventService.PublishException = new BadRequestException(
            "An event must have at least one shift before it can be published.");

        var response = await SendAsync(
            HttpMethod.Post,
            "/api/events/12/publish",
            Roles.Coordinator);

        await AssertM20ResponseAsync(response, 400, "Bad Request");
    }

    [Fact]
    public async Task DeleteEvent_WithSignups_Returns409M20()
    {
        _eventService.DeleteException = new ConflictException(
            "This event has sign-ups and cannot be deleted. Cancel the event instead.");

        var response = await SendAsync(
            HttpMethod.Delete,
            "/api/events/12",
            Roles.Coordinator);

        await AssertM20ResponseAsync(response, 409, "Conflict");
    }

    [Fact]
    public void ShiftEndpoints_UseCentralEventStaffPolicy()
    {
        var createPolicy = typeof(ShiftsController)
            .GetMethod(nameof(ShiftsController.Create))!
            .GetCustomAttribute<AuthorizeAttribute>()!;
        var updatePolicy = typeof(ShiftsController)
            .GetMethod(nameof(ShiftsController.Update))!
            .GetCustomAttribute<AuthorizeAttribute>()!;

        Assert.Equal(AuthorizationPolicies.EventStaff, createPolicy.Policy);
        Assert.Equal(AuthorizationPolicies.EventStaff, updatePolicy.Policy);
    }

    [Fact]
    public void EventPublishAndDelete_UseCentralEventStaffPolicy()
    {
        var publishPolicy = typeof(EventsController)
            .GetMethod(nameof(EventsController.Publish))!
            .GetCustomAttribute<AuthorizeAttribute>()!;
        var deletePolicy = typeof(EventsController)
            .GetMethod(nameof(EventsController.Delete))!
            .GetCustomAttribute<AuthorizeAttribute>()!;

        Assert.Equal(AuthorizationPolicies.EventStaff, publishPolicy.Policy);
        Assert.Equal(AuthorizationPolicies.EventStaff, deletePolicy.Policy);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? role = null,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (!string.IsNullOrWhiteSpace(role))
        {
            request.Headers.Add("X-Test-Role", role);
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

    private static object Body() => new
    {
        startTime = Future(),
        endTime = Future().AddHours(2),
        capacity = 3
    };

    private static DateTime Future() =>
        DateTime.UtcNow.Date.AddDays(7).AddHours(9);

    private static async Task AssertM20ResponseAsync(
        HttpResponseMessage response,
        int statusCode,
        string title)
    {
        Assert.Equal(statusCode, (int)response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(statusCode, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.Equal(title, json.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("message").GetString()));
    }

    private sealed record CreateCall(int EventId, CreateShiftRequestDto Request);
    private sealed record UpdateCall(int ShiftId, UpdateShiftRequestDto Request);

    private sealed class RecordingShiftService : IShiftService
    {
        public List<CreateCall> CreateCalls { get; } = [];
        public List<UpdateCall> UpdateCalls { get; } = [];
        public Exception? CreateException { get; set; }
        public Exception? UpdateException { get; set; }
        public Exception? SignUpException { get; set; }

        public Task<ShiftSignupResponseDto> CancelSignupAsync(int signupId, int userId)
        {
            throw new NotImplementedException();
        }
        public Task<ShiftSignupResponseDto> RejectSignupAsync(int signupId, string? reason = null)
        {
            throw new NotImplementedException();
        }
        public Task<ShiftResponseDto> CreateShiftAsync(
            int eventId,
            CreateShiftRequestDto request)
        {
            if (CreateException is not null)
            {
                throw CreateException;
            }

            CreateCalls.Add(new CreateCall(eventId, request));

            return Task.FromResult(new ShiftResponseDto(
                Id: 1,
                EventId: eventId,
                Title: request.Title ?? "Shift",
                StartTime: request.StartTime,
                EndTime: request.EndTime,
                Capacity: request.Capacity,
                ApprovedSignups: 0,
                PlacesLeft: request.Capacity));
        }

        public Task<ShiftResponseDto> UpdateShiftAsync(
            int shiftId,
            UpdateShiftRequestDto request)
        {
            if (UpdateException is not null)
            {
                throw UpdateException;
            }

            UpdateCalls.Add(new UpdateCall(shiftId, request));

            return Task.FromResult(new ShiftResponseDto(
                Id: shiftId,
                EventId: 10,
                Title: request.Title ?? "Shift",
                StartTime: request.StartTime,
                EndTime: request.EndTime,
                Capacity: request.Capacity,
                ApprovedSignups: 0,
                PlacesLeft: request.Capacity));
        }

        public Task<IReadOnlyList<MyShiftItemDto>> GetMyShiftsAsync(
            int userId,
            DateTime? from,
            DateTime? to) =>
            Task.FromResult<IReadOnlyList<MyShiftItemDto>>([]);

        public Task<IReadOnlyList<ShiftSignupResponseDto>> GetPendingSignupsAsync(int eventId)
        {
            return Task.FromResult<IReadOnlyList<ShiftSignupResponseDto>>([]);
        }

        public Task<IReadOnlyList<ShiftRosterEntryDto>> GetShiftRosterAsync(int shiftId) =>
            Task.FromResult<IReadOnlyList<ShiftRosterEntryDto>>([]);

        public Task<ShiftSignupResponseDto> SignUpAsync(int shiftId, int userId)
        {
            if (SignUpException is not null)
            {
                throw SignUpException;
            }

            return Task.FromResult(new ShiftSignupResponseDto(
                Id: 1,
                ShiftId: shiftId,
                UserId: userId,
                Status: ShiftSignupStatuses.Pending,
                SignedUpAt: DateTime.UtcNow));
        }

        public Task<ShiftSignupResponseDto> ApproveSignupAsync(int signupId)
        {
            return Task.FromResult(new ShiftSignupResponseDto(
                Id: signupId,
                ShiftId: 1,
                UserId: 1,
                Status: ShiftSignupStatuses.Approved,
                SignedUpAt: DateTime.UtcNow));
        }
    }

    private sealed class RecordingEventService : IEventService
    {
        public List<int> PublishCalls { get; } = [];
        public List<int> DeleteCalls { get; } = [];
        public Exception? PublishException { get; set; }
        public Exception? DeleteException { get; set; }

        public Task<EventResponseDto> CreateEventAsync(CreateEventRequestDto request) =>
            throw new NotSupportedException();

        public Task<EventResponseDto> GetEventByIdAsync(int id) =>
            throw new NotSupportedException();

        public Task<PageResult<EventResponseDto>> GetVisibleEventsAsync(
            int? userId = null,
            string? role = null,
            int page = 1,
            int pageSize = 10,
            string? search = null,
            string? city = null,
            int? skillId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sortBy = null,
            string? sortDir = null,
            string? status = null,
            bool? mine = null) =>
            throw new NotSupportedException();

        public Task<EventResponseDto> UpdateEventAsync(
            int id,
            UpdateEventRequestDto request) =>
            throw new NotSupportedException();

        public Task<EventResponseDto> PublishEventAsync(int id)
        {
            if (PublishException is not null)
            {
                throw PublishException;
            }

            PublishCalls.Add(id);
            return Task.FromResult(new EventResponseDto { Id = id, Status = "Published" });
        }

        public Task<EventResponseDto> CancelEventAsync(int id) =>
            throw new NotImplementedException();

        public Task DeleteEventAsync(int id)
        {
            if (DeleteException is not null)
            {
                throw DeleteException;
            }

            DeleteCalls.Add(id);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedCurrentUser(int userId, string role) : ICurrentUser
    {
        public int UserId => userId;
        public string Role => role;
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