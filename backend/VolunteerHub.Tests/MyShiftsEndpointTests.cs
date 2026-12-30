using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repositories;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Service;
using VolunteerHub.Infra.Storage;

namespace VolunteerHub.Tests;

/// <summary>
/// F43: real HTTP pipeline tests for GET /api/me/shifts backed by isolated
/// in-memory SQLite. SQLite does not prove PostgreSQL concurrency behavior;
/// cancellation business rules are covered by existing lifecycle tests too.
/// </summary>
public sealed class MyShiftsEndpointTests : IAsyncLifetime
{
    private MyShiftsHost _host = null!;

    public async Task InitializeAsync() => _host = await MyShiftsHost.CreateAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    private DateTime Day(int offset) => DateTime.UtcNow.Date.AddDays(offset);

    [Fact]
    public async Task AnonymousRequest_ReturnsM20Shaped401()
    {
        var response = await _host.SendAsync(HttpMethod.Get, "/api/me/shifts");
        await AssertM20Async(response, 401, "Unauthorized");
    }

    [Theory]
    [InlineData(Roles.Admin)]
    [InlineData(Roles.Coordinator)]
    public async Task NonVolunteerRole_ReturnsM20Shaped403(string role)
    {
        var response = await _host.SendAsync(HttpMethod.Get, "/api/me/shifts", role, _host.AdminId);
        await AssertM20Async(response, 403, "Forbidden");
    }

    [Fact]
    public async Task Volunteer_RetrievesOnlyOwnSignups_InStartTimeOrder()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Community Cleanup", "City Park", "Amman");
        var later = await _host.SeedShiftAsync(ev.Id, Day(12).AddHours(10), "Later Shift", 4);
        var earlier = await _host.SeedShiftAsync(ev.Id, Day(10).AddHours(8), "Earlier Shift", 4);

        var mineLater = await _host.SeedSignupAsync(later.Id, _host.Volunteer1, ShiftSignupStatuses.Pending);
        var mineEarlier = await _host.SeedSignupAsync(earlier.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        await _host.SeedSignupAsync(later.Id, _host.Volunteer2, ShiftSignupStatuses.Approved);

        var response = await _host.SendAsync(HttpMethod.Get, "/api/me/shifts", Roles.Volunteer, _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await ReadItemsAsync(response);
        Assert.Equal([mineEarlier.Id, mineLater.Id], items.Select(i => i.ShiftSignupId).ToArray());
        Assert.All(items, item => Assert.Equal(_host.Volunteer1, item.UserId));
    }

    [Fact]
    public async Task UserIdQueryParameter_IsIgnored_IdentityComesFromTokenOnly()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Shared Event", "Hall", "Irbid");
        var shift = await _host.SeedShiftAsync(ev.Id, Day(10).AddHours(9), "Morning", 4);
        var mine = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Pending);

        var response = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/me/shifts?userId={_host.Volunteer2}",
            Roles.Volunteer,
            _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await ReadItemsAsync(response);
        Assert.Equal([mine.Id], items.Select(i => i.ShiftSignupId).ToArray());
    }

    [Fact]
    public async Task AllSignupStatuses_AreReturned()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Status Event", "Center", "Amman");
        var statuses = new[]
        {
            ShiftSignupStatuses.Pending,
            ShiftSignupStatuses.Approved,
            ShiftSignupStatuses.Rejected,
            ShiftSignupStatuses.Cancelled,
            ShiftSignupStatuses.Attended,
            ShiftSignupStatuses.NoShow
        };

        for (var i = 0; i < statuses.Length; i++)
        {
            var shift = await _host.SeedShiftAsync(ev.Id, Day(10 + i).AddHours(9), $"Shift {i}", 5);
            await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, statuses[i]);
        }

        var response = await _host.SendAsync(HttpMethod.Get, "/api/me/shifts", Roles.Volunteer, _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await ReadItemsAsync(response);
        Assert.Equal(statuses, items.Select(i => i.Status).ToArray());
    }

    [Fact]
    public async Task MapsSignupShiftEventDetailsAndCapacity()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Food Drive", "Main Square", "Zarqa");
        var shift = await _host.SeedShiftAsync(ev.Id, Day(15).AddHours(9), "Sorting", 3);
        var signup = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved, "Confirmed");
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Approved);

        var response = await _host.SendAsync(HttpMethod.Get, "/api/me/shifts", Roles.Volunteer, _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement[0];

        Assert.Equal(signup.Id, root.GetProperty("shiftSignupId").GetInt32());
        Assert.Equal(shift.Id, root.GetProperty("shiftId").GetInt32());
        Assert.Equal("Sorting", root.GetProperty("shiftTitle").GetString());
        Assert.Equal(shift.StartTime, root.GetProperty("shiftStartTime").GetDateTime());
        Assert.Equal(shift.EndTime, root.GetProperty("shiftEndTime").GetDateTime());
        Assert.Equal(ev.Id, root.GetProperty("eventId").GetInt32());
        Assert.Equal("Food Drive", root.GetProperty("eventTitle").GetString());
        Assert.Equal("Main Square", root.GetProperty("eventLocation").GetString());
        Assert.Equal("Zarqa", root.GetProperty("eventCity").GetString());
        Assert.Equal(ShiftSignupStatuses.Approved, root.GetProperty("status").GetString());
        Assert.Equal("Confirmed", root.GetProperty("decisionReason").GetString());
        Assert.Equal(signup.SignedUpAt, root.GetProperty("signedUpAt").GetDateTime());
        Assert.Equal(3, root.GetProperty("capacity").GetInt32());
        Assert.Equal(2, root.GetProperty("approvedSignups").GetInt32());
        Assert.Equal(1, root.GetProperty("placesLeft").GetInt32());
    }

    [Fact]
    public async Task VolunteerWithNoSignups_ReturnsEmptyArray()
    {
        var response = await _host.SendAsync(HttpMethod.Get, "/api/me/shifts", Roles.Volunteer, _host.Volunteer3);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Array, json.RootElement.ValueKind);
        Assert.Empty(json.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task FromFilter_IncludesWholeStartDay_AndExcludesEarlierShifts()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Range Event", "Park", "Amman");
        var before = await _host.SeedShiftAsync(ev.Id, Day(9).AddHours(23), "Before", 4);
        var onFrom = await _host.SeedShiftAsync(ev.Id, Day(10).AddHours(0), "On From", 4);
        var after = await _host.SeedShiftAsync(ev.Id, Day(11).AddHours(10), "After", 4);
        var beforeSignup = await _host.SeedSignupAsync(before.Id, _host.Volunteer1, ShiftSignupStatuses.Pending);
        var onFromSignup = await _host.SeedSignupAsync(onFrom.Id, _host.Volunteer1, ShiftSignupStatuses.Pending);
        var afterSignup = await _host.SeedSignupAsync(after.Id, _host.Volunteer1, ShiftSignupStatuses.Cancelled);

        var response = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/me/shifts?from={Day(10):yyyy-MM-dd}",
            Roles.Volunteer,
            _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await ReadItemsAsync(response);
        Assert.Equal([onFromSignup.Id, afterSignup.Id], items.Select(i => i.ShiftSignupId).ToArray());
        Assert.DoesNotContain(beforeSignup.Id, items.Select(i => i.ShiftSignupId));
    }

    [Fact]
    public async Task ToFilter_IncludesWholeEndDay_AndExcludesLaterShifts()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Range Event", "Park", "Amman");
        var before = await _host.SeedShiftAsync(ev.Id, Day(9).AddHours(9), "Before", 4);
        var onTo = await _host.SeedShiftAsync(ev.Id, Day(10).AddHours(23), "On To", 4);
        var after = await _host.SeedShiftAsync(ev.Id, Day(11).AddHours(0), "After", 4);
        var beforeSignup = await _host.SeedSignupAsync(before.Id, _host.Volunteer1, ShiftSignupStatuses.Pending);
        var onToSignup = await _host.SeedSignupAsync(onTo.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        var afterSignup = await _host.SeedSignupAsync(after.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);

        var response = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/me/shifts?to={Day(10):yyyy-MM-dd}",
            Roles.Volunteer,
            _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await ReadItemsAsync(response);
        Assert.Equal([beforeSignup.Id, onToSignup.Id], items.Select(i => i.ShiftSignupId).ToArray());
        Assert.DoesNotContain(afterSignup.Id, items.Select(i => i.ShiftSignupId));
    }

    [Fact]
    public async Task CombinedFromAndToFilter_ReturnsOnlyRangeWithoutStatusFiltering()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Range Event", "Park", "Amman");
        var s1 = await _host.SeedShiftAsync(ev.Id, Day(9).AddHours(9), "S1", 4);
        var s2 = await _host.SeedShiftAsync(ev.Id, Day(10).AddHours(9), "S2", 4);
        var s3 = await _host.SeedShiftAsync(ev.Id, Day(11).AddHours(9), "S3", 4);
        var s4 = await _host.SeedShiftAsync(ev.Id, Day(12).AddHours(9), "S4", 4);
        await _host.SeedSignupAsync(s1.Id, _host.Volunteer1, ShiftSignupStatuses.Pending);
        var inRange1 = await _host.SeedSignupAsync(s2.Id, _host.Volunteer1, ShiftSignupStatuses.Rejected);
        var inRange2 = await _host.SeedSignupAsync(s3.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        await _host.SeedSignupAsync(s4.Id, _host.Volunteer1, ShiftSignupStatuses.Pending);

        var response = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/me/shifts?from={Day(10):yyyy-MM-dd}&to={Day(11):yyyy-MM-dd}",
            Roles.Volunteer,
            _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await ReadItemsAsync(response);
        Assert.Equal([inRange1.Id, inRange2.Id], items.Select(i => i.ShiftSignupId).ToArray());
        Assert.Contains(items, i => i.Status == ShiftSignupStatuses.Rejected);
        Assert.Contains(items, i => i.Status == ShiftSignupStatuses.Approved);
    }

    [Theory]
    [InlineData(10, 9)]
    [InlineData(10, 10)]
    public async Task InvalidDateRange_ReturnsStandardBadRequest(int fromDay, int toDay)
    {
        var from = fromDay == toDay
            ? $"{Day(fromDay):yyyy-MM-dd}T12:00:00Z"
            : $"{Day(fromDay):yyyy-MM-dd}";
        var to = $"{Day(toDay):yyyy-MM-dd}";

        var response = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/me/shifts?from={from}&to={to}",
            Roles.Volunteer,
            _host.Volunteer1);

        await AssertM20Async(response, 400, "Bad Request");
    }

    [Fact]
    public async Task ExistingCancellation_StillWorks_AndCancelledStatusAppearsInMyShifts()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Cancellation Event", "Park", "Amman");
        var shift = await _host.SeedShiftAsync(ev.Id, Day(10).AddHours(9), "Future Shift", 4);
        var signup = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);

        var cancel = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/signups/{signup.Id}/cancel",
            Roles.Volunteer,
            _host.Volunteer1);

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        using (var json = JsonDocument.Parse(await cancel.Content.ReadAsStringAsync()))
        {
            Assert.Equal(ShiftSignupStatuses.Cancelled, json.RootElement.GetProperty("status").GetString());
        }

        var mine = await _host.SendAsync(HttpMethod.Get, "/api/me/shifts", Roles.Volunteer, _host.Volunteer1);
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        var items = await ReadItemsAsync(mine);
        Assert.Single(items);
        Assert.Equal(signup.Id, items[0].ShiftSignupId);
        Assert.Equal(ShiftSignupStatuses.Cancelled, items[0].Status);
    }

    [Fact]
    public async Task ExistingCancellationRules_OwnershipAnd24HourCutoff_AreUnchanged()
    {
        var ev = await _host.SeedEventAsync(_host.CoordinatorId, "Rules Event", "Park", "Amman");
        var future = await _host.SeedShiftAsync(ev.Id, Day(10).AddHours(9), "Future", 4);
        var soon = await _host.SeedShiftAsync(ev.Id, DateTime.UtcNow.AddHours(2), "Soon", 4);
        var otherSignup = await _host.SeedSignupAsync(future.Id, _host.Volunteer2, ShiftSignupStatuses.Pending);
        var soonSignup = await _host.SeedSignupAsync(soon.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);

        var forbidden = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/signups/{otherSignup.Id}/cancel",
            Roles.Volunteer,
            _host.Volunteer1);
        await AssertM20Async(forbidden, 403, "Forbidden");

        var tooLate = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/signups/{soonSignup.Id}/cancel",
            Roles.Volunteer,
            _host.Volunteer1);
        await AssertM20Async(tooLate, 400, "Bad Request");
    }

    private static async Task<List<InspectDto>> ReadItemsAsync(HttpResponseMessage response)
    {
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.EnumerateArray()
            .Select(item => new InspectDto(
                item.GetProperty("shiftSignupId").GetInt32(),
                item.GetProperty("userId").GetInt32(),
                item.GetProperty("status").GetString()!))
            .ToList();
    }

    private static async Task AssertM20Async(HttpResponseMessage response, int statusCode, string title)
    {
        Assert.Equal((HttpStatusCode)statusCode, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(statusCode, root.GetProperty("statusCode").GetInt32());
        Assert.Equal(title, root.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
    }

    private sealed record InspectDto(int ShiftSignupId, int UserId, string Status);

    private sealed class MyShiftsHost : IAsyncDisposable
    {
        public WebApplication App = null!;
        public HttpClient Client = null!;
        public int CoordinatorId;
        public int AdminId;
        public int Volunteer1;
        public int Volunteer2;
        public int Volunteer3;
        private SqliteConnection _connection = null!;
        private AppDbContext _db = null!;

        public static async Task<MyShiftsHost> CreateAsync()
        {
            var h = new MyShiftsHost();
            h._connection = new SqliteConnection("Data Source=:memory:");
            await h._connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(h._connection).Options;
            h._db = new AppDbContext(options);
            h._db.Database.EnsureCreated();

            var coordinatorRole = await h.EnsureRoleAsync(Roles.Coordinator);
            var adminRole = await h.EnsureRoleAsync(Roles.Admin);
            var volunteerRole = await h.EnsureRoleAsync(Roles.Volunteer);
            h.CoordinatorId = await h.AddUserAsync("Coordinator", coordinatorRole.Id);
            h.AdminId = await h.AddUserAsync("Admin", adminRole.Id);
            h.Volunteer1 = await h.AddUserAsync("Volunteer One", volunteerRole.Id);
            h.Volunteer2 = await h.AddUserAsync("Volunteer Two", volunteerRole.Id);
            h.Volunteer3 = await h.AddUserAsync("Volunteer Three", volunteerRole.Id);

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddAuthentication("Test")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            builder.Services.AddScoped<TestCurrentUserState>();
            builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<TestCurrentUserState>());
            builder.Services.AddScoped(_ => new AppDbContext(options));
            builder.Services.AddScoped<IEventRepository, EventRepository>();
            builder.Services.AddScoped<IShiftRepository, ShiftRepository>();
            builder.Services.AddScoped<IEventOwnershipGuard, EventOwnershipGuard>();
            builder.Services.AddScoped<INotificationDispatcher, NoOpNotificationDispatcher>();
            builder.Services.AddScoped<IReminderScheduler, NoOpReminderScheduler>();
            builder.Services.AddScoped<IShiftService, ShiftService>();
            builder.Services.AddValidatorsFromAssemblyContaining<CreateShiftRequestDtoValidator>();
            builder.Services.AddControllers().AddApplicationPart(typeof(MyShiftsController).Assembly);
            builder.Services.AddVolunteerHubAuthorization();

            var app = builder.Build();
            app.UseExceptionHandling();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            h.App = app;
            h.Client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
            return h;
        }

        public async Task<HttpResponseMessage> SendAsync(
            HttpMethod method,
            string path,
            string? role = null,
            int? userId = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (role is not null)
            {
                request.Headers.Add(TestAuthHandler.RoleHeader, role);
                request.Headers.Add(TestAuthHandler.UserIdHeader, (userId ?? 1).ToString());
            }

            return await Client.SendAsync(request);
        }

        public async Task<Event> SeedEventAsync(int coordinatorId, string title, string location, string city)
        {
            var start = DateTime.UtcNow.Date.AddDays(1);
            var entity = new Event
            {
                Title = title,
                Description = "Test event",
                Location = location,
                City = city,
                StartDate = start,
                EndDate = start.AddDays(60),
                Status = "Published",
                CoordinatorId = coordinatorId,
                CreatedAt = DateTime.UtcNow
            };
            _db.Events.Add(entity);
            await _db.SaveChangesAsync();
            return entity;
        }

        public async Task<Shift> SeedShiftAsync(int eventId, DateTime start, string title, int capacity)
        {
            var shift = new Shift
            {
                EventId = eventId,
                Title = title,
                StartTime = DateTime.SpecifyKind(start, DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(start.AddHours(2), DateTimeKind.Utc),
                Capacity = capacity
            };
            _db.Shifts.Add(shift);
            await _db.SaveChangesAsync();
            return shift;
        }

        public async Task<ShiftSignup> SeedSignupAsync(
            int shiftId,
            int userId,
            string status,
            string? decisionReason = null)
        {
            var signup = new ShiftSignup
            {
                ShiftId = shiftId,
                UserId = userId,
                Status = status,
                DecisionReason = decisionReason,
                SignedUpAt = DateTime.UtcNow
            };
            _db.ShiftSignups.Add(signup);
            await _db.SaveChangesAsync();
            return signup;
        }

        private async Task<Role> EnsureRoleAsync(string name)
        {
            var role = await _db.Roles.FirstOrDefaultAsync(r => r.Name == name);
            if (role is not null) return role;
            role = new Role { Name = name };
            _db.Roles.Add(role);
            await _db.SaveChangesAsync();
            return role;
        }

        private async Task<int> AddUserAsync(string name, int roleId)
        {
            var user = new User
            {
                FullName = name,
                Email = $"{Guid.NewGuid():N}@test.local",
                PasswordHash = "x",
                RoleId = roleId,
                IsActive = true
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            return user.Id;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class TestCurrentUserState : ICurrentUser
    {
        public int UserId { get; set; } = 1;
        public string Role { get; set; } = Roles.Volunteer;
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        TestCurrentUserState state)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string RoleHeader = "X-Test-Role";
        public const string UserIdHeader = "X-Test-UserId";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers[RoleHeader].ToString();
            if (string.IsNullOrWhiteSpace(role))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var userId = int.TryParse(Request.Headers[UserIdHeader].ToString(), out var id) ? id : 1;
            state.UserId = userId;
            state.Role = role;

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            return Task.FromResult(
                AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
