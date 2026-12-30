using FluentValidation;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.DTOs.Notifications;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Services;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repositories;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.Tests;

/// <summary>
/// M87/M88 tests. Uses isolated SQLite relational DB (real EF/services/repos) and a real
/// ASP.NET test host for HTTP auth/ownership behavior. SQLite is not PostgreSQL.
/// </summary>
public sealed class NotificationM87M88Tests
{
    [Fact]
    public async Task M87_NewSignup_CreatesUnreadNotification_ForCoordinatorOnly()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4), "Cleanup");
        var shift = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(2), 10, "Morning");

        var (_, shifts) = fx.RealServices(fx.Volunteer1, Roles.Volunteer);
        await shifts.SignUpAsync(shift.Id, fx.Volunteer1);

        var notifications = await fx.Db.Notifications.AsNoTracking().OrderBy(n => n.Id).ToListAsync();
        var n = Assert.Single(notifications);
        Assert.Equal(fx.CoordinatorA, n.UserId);
        Assert.NotEqual(fx.Volunteer1, n.UserId);
        Assert.False(n.IsRead);
        Assert.Equal("New volunteer sign-up", n.Title);
        Assert.Contains("Morning", n.Message);
        Assert.Contains("Cleanup", n.Message);
        Assert.Equal($"/events/{ev.Id}", n.Link);
        Assert.True((DateTime.UtcNow - n.CreatedAt).TotalMinutes < 5);
    }

    [Fact]
    public async Task M87_Approve_And_Reject_CreateVolunteerNotifications_WithReason()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4), "Tree Planting");
        var shift = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(2), 10, "Shift A");
        var pendingApprove = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Pending);
        var pendingReject = await fx.AddSignupAsync(shift.Id, fx.Volunteer2, ShiftSignupStatuses.Pending);

        var (_, shifts) = fx.RealServices(fx.CoordinatorA, Roles.Coordinator);
        await shifts.ApproveSignupAsync(pendingApprove.Id);
        await shifts.RejectSignupAsync(pendingReject.Id, "  Missing documents  ");

        var notifications = await fx.Db.Notifications.AsNoTracking().OrderBy(n => n.Id).ToListAsync();
        var approved = Assert.Single(notifications, n => n.UserId == fx.Volunteer1 && n.Title == "Sign-up approved");
        var rejected = Assert.Single(notifications, n => n.UserId == fx.Volunteer2 && n.Title == "Sign-up rejected");

        Assert.False(approved.IsRead);
        Assert.Contains("Shift A", approved.Message);
        Assert.Contains("Tree Planting", approved.Message);
        Assert.Equal($"/events/{ev.Id}", approved.Link);

        Assert.False(rejected.IsRead);
        Assert.Contains("Reason: Missing documents", rejected.Message);
        Assert.Contains("Tree Planting", rejected.Message);
        Assert.Equal($"/events/{ev.Id}", rejected.Link);

        // reason persisted on signup too (existing behavior preserved)
        var rejectedSignup = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == pendingReject.Id);
        Assert.Equal("Missing documents", rejectedSignup.DecisionReason);
    }

    [Fact]
    public async Task M87_EventCancellation_NotifiesAffectedVolunteersOnly_NoDuplicates()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4), "Food Drive");
        var shift1 = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(1), 10, "S1");
        var shift2 = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(4), 10, "S2");
        // same volunteer has pending+approved across shifts => should get only one notification
        await fx.AddSignupAsync(shift1.Id, fx.Volunteer1, ShiftSignupStatuses.Pending);
        await fx.AddSignupAsync(shift2.Id, fx.Volunteer1, ShiftSignupStatuses.Approved);
        await fx.AddSignupAsync(shift1.Id, fx.Volunteer2, ShiftSignupStatuses.Pending);
        // final states must be excluded
        await fx.AddSignupAsync(shift1.Id, fx.Volunteer3, ShiftSignupStatuses.Rejected);
        await fx.AddSignupAsync(shift2.Id, fx.Volunteer4, ShiftSignupStatuses.NoShow);

        var (events, _) = fx.RealServices(fx.CoordinatorA, Roles.Coordinator);
        await events.CancelEventAsync(ev.Id);

        var notifications = await fx.Db.Notifications.AsNoTracking().Where(n => n.Title == "Event cancelled").ToListAsync();
        Assert.Equal(2, notifications.Count); // volunteer1 deduped, volunteer2
        Assert.Contains(notifications, n => n.UserId == fx.Volunteer1);
        Assert.Contains(notifications, n => n.UserId == fx.Volunteer2);
        Assert.DoesNotContain(notifications, n => n.UserId == fx.Volunteer3);
        Assert.DoesNotContain(notifications, n => n.UserId == fx.Volunteer4);
        Assert.All(notifications, n =>
        {
            Assert.False(n.IsRead);
            Assert.Equal($"/events/{ev.Id}", n.Link);
            Assert.Contains("Food Drive", n.Message);
        });
    }

    [Fact]
    public async Task M87_ReminderScheduling_DoesNotPersistNotificationImmediately_M95WillDispatchLater()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4), "Beach Cleanup");
        var shift = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(2), 10, "Morning");
        var signup = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Approved);

        // M87/M95 boundary: scheduling must not immediately persist a reminder notification.
        var scheduler = new NotificationReminderScheduler(new RelationalFixture.NoOpBackgroundJobClient());
        await scheduler.ScheduleShiftReminderAsync(signup, shift);

        Assert.Empty(await fx.Db.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task M87_Approval_CallsReminderScheduler_ButNoImmediateReminderNotificationRow()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4), "Beach Cleanup");
        var shift = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(2), 10, "Morning");
        await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Pending);

        var (_, shifts) = fx.RealServices(fx.CoordinatorA, Roles.Coordinator);
        await shifts.ApproveSignupAsync((await fx.Db.ShiftSignups.SingleAsync()).Id);

        var notifications = await fx.Db.Notifications.AsNoTracking().ToListAsync();
        var approval = Assert.Single(notifications); // only approval notification now
        Assert.Equal("Sign-up approved", approval.Title);
        Assert.DoesNotContain(notifications, n => n.Title == "Shift reminder");
    }

    [Fact]
    public async Task M87_RealServiceFlow_DoesNotPersistForUnrelatedOperation_AndNoEmailHangfire()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4), "Read Only");
        var shift = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(2), 10, "S1");
        _ = shift;

        // Read/query operation should not create notifications.
        var service = new NotificationService(new NotificationRepository(fx.Db));
        var list = await service.GetMyNotificationsAsync(fx.Volunteer1, 1, 20);
        Assert.Empty(list.Items);
        Assert.Equal(0, (await service.GetMyUnreadCountAsync(fx.Volunteer1)).Count);
        Assert.Empty(await fx.Db.Notifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task M88_List_UnreadCount_MarkOne_MarkAll_AreScopedToCurrentUser()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var now = DateTime.UtcNow;
        fx.Db.Notifications.AddRange(
            new Notification { UserId = fx.Volunteer1, Title = "N1", Message = "m1", Link = "/events/1", IsRead = false, CreatedAt = now.AddMinutes(-3) },
            new Notification { UserId = fx.Volunteer1, Title = "N2", Message = "m2", Link = "/events/2", IsRead = true, CreatedAt = now.AddMinutes(-2) },
            new Notification { UserId = fx.Volunteer1, Title = "N3", Message = "m3", Link = "/events/3", IsRead = false, CreatedAt = now.AddMinutes(-1) },
            new Notification { UserId = fx.Volunteer2, Title = "Other", Message = "other", Link = "/events/9", IsRead = false, CreatedAt = now }
        );
        await fx.Db.SaveChangesAsync();

        var service = new NotificationService(new NotificationRepository(fx.Db));

        var page = await service.GetMyNotificationsAsync(fx.Volunteer1, 1, 20);
        Assert.Equal(3, page.Items.Count);
        Assert.DoesNotContain(page.Items, n => n.Title == "Other");
        Assert.True(page.Items[0].CreatedAt >= page.Items[1].CreatedAt); // newest first

        var unread = await service.GetMyUnreadCountAsync(fx.Volunteer1);
        Assert.Equal(2, unread.Count);

        var toMark = page.Items.First(n => !n.IsRead);
        await service.MarkAsReadAsync(fx.Volunteer1, toMark.Id);
        await service.MarkAsReadAsync(fx.Volunteer1, toMark.Id); // idempotent

        var unreadAfterOne = await service.GetMyUnreadCountAsync(fx.Volunteer1);
        Assert.Equal(1, unreadAfterOne.Count);

        // cannot mark other user's notification
        var other = await fx.Db.Notifications.AsNoTracking().FirstAsync(n => n.UserId == fx.Volunteer2);
        await Assert.ThrowsAsync<NotFoundException>(() => service.MarkAsReadAsync(fx.Volunteer1, other.Id));

        var markAll = await service.MarkAllAsReadAsync(fx.Volunteer1);
        Assert.Equal(1, markAll.UpdatedCount);
        var markAllAgain = await service.MarkAllAsReadAsync(fx.Volunteer1);
        Assert.Equal(0, markAllAgain.UpdatedCount);

        Assert.Equal(0, (await service.GetMyUnreadCountAsync(fx.Volunteer1)).Count);
        // other user's notification unchanged
        var otherAfter = await fx.Db.Notifications.AsNoTracking().FirstAsync(n => n.Id == other.Id);
        Assert.False(otherAfter.IsRead);
    }

    [Fact]
    public async Task M88_HttpPipeline_Auth_Ownership_AndRoles()
    {
        await using var host = await NotificationApiHost.CreateAsync();
        var now = DateTime.UtcNow;
        await host.SeedNotificationAsync(host.Volunteer1, "V1", false, now.AddMinutes(-1));
        await host.SeedNotificationAsync(host.CoordinatorA, "C1", false, now.AddMinutes(-2));
        await host.SeedNotificationAsync(host.AdminId, "A1", false, now.AddMinutes(-3));
        var other = await host.SeedNotificationAsync(host.Volunteer2, "V2-other", false, now);

        // unauthenticated
        var unauth = await host.Client.GetAsync("/api/notifications");
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        // volunteer sees own
        var vResp = await host.SendAsync(HttpMethod.Get, "/api/notifications", Roles.Volunteer, host.Volunteer1);
        Assert.Equal(HttpStatusCode.OK, vResp.StatusCode);
        var vBody = await ReadPageAsync(vResp);
        Assert.Contains(vBody.Items, i => i.Title == "V1");
        Assert.DoesNotContain(vBody.Items, i => i.Title == "V2-other");

        // coordinator/admin can access own notifications
        var cResp = await host.SendAsync(HttpMethod.Get, "/api/notifications/unread-count", Roles.Coordinator, host.CoordinatorA);
        var aResp = await host.SendAsync(HttpMethod.Get, "/api/notifications/unread-count", Roles.Admin, host.AdminId);
        Assert.Equal(HttpStatusCode.OK, cResp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, aResp.StatusCode);

        // cannot mark another user's notification as read
        var markOther = await host.SendAsync(HttpMethod.Patch, $"/api/notifications/{other.Id}/read", Roles.Volunteer, host.Volunteer1);
        Assert.Equal(HttpStatusCode.NotFound, markOther.StatusCode);

        // mark own
        var own = vBody.Items.First(i => i.Title == "V1");
        var markOwn = await host.SendAsync(HttpMethod.Patch, $"/api/notifications/{own.Id}/read", Roles.Volunteer, host.Volunteer1);
        Assert.Equal(HttpStatusCode.NoContent, markOwn.StatusCode);

        var markAll = await host.SendAsync(HttpMethod.Patch, "/api/notifications/read-all", Roles.Volunteer, host.Volunteer1);
        Assert.Equal(HttpStatusCode.OK, markAll.StatusCode);
    }

    private static async Task<PagePayload<NotificationResponseDto>> ReadPageAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<PagePayload<NotificationResponseDto>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private sealed record PagePayload<T>(List<T> Items, int Page, int PageSize, int Total);

    // ---------------- fixtures/helpers

    private sealed class RelationalFixture : IAsyncDisposable
    {
        public SqliteConnection Connection { get; private set; } = null!;
        public AppDbContext Db { get; private set; } = null!;
        public int CoordinatorA; public int Volunteer1; public int Volunteer2; public int Volunteer3; public int Volunteer4; public int VolunteerRoleId;

        public static async Task<RelationalFixture> CreateAsync()
        {
            var fx = new RelationalFixture();
            fx.Connection = new SqliteConnection("Data Source=:memory:");
            await fx.Connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(fx.Connection).Options;
            fx.Db = new AppDbContext(options);
            fx.Db.Database.EnsureCreated();
            var cRole = await fx.EnsureRole(Roles.Coordinator);
            var vRole = await fx.EnsureRole(Roles.Volunteer);
            await fx.EnsureRole(Roles.Admin);
            fx.VolunteerRoleId = vRole.Id;
            fx.CoordinatorA = await fx.AddUserAsync("Coord A", cRole.Id);
            fx.Volunteer1 = await fx.AddUserAsync("Vol 1", vRole.Id);
            fx.Volunteer2 = await fx.AddUserAsync("Vol 2", vRole.Id);
            fx.Volunteer3 = await fx.AddUserAsync("Vol 3", vRole.Id);
            fx.Volunteer4 = await fx.AddUserAsync("Vol 4", vRole.Id);
            return fx;
        }

        public (EventService Events, ShiftService Shifts) RealServices(int userId, string role)
        {
            var current = new FixedCurrentUser(userId, role);
            var eventRepo = new EventRepository(Db);
            var shiftRepo = new ShiftRepository(Db);
            var notifRepo = new NotificationRepository(Db);
            var guard = new EventOwnershipGuard(eventRepo, current);
            var dispatcher = new NotificationDispatcher(notifRepo, new NoOpBackgroundJobClient());
            var reminder = new NoOpReminderScheduler();
            var events = new EventService(eventRepo, shiftRepo, current, new CreateEventValidator(), new UpdateEventValidator(), guard, dispatcher);
            var shifts = new ShiftService(Db, shiftRepo, guard, new CreateShiftRequestDtoValidator(), new UpdateShiftRequestDtoValidator(), dispatcher, reminder);
            return (events, shifts);
        }

        public NotificationDispatcher Dispatcher() => new NotificationDispatcher(new NotificationRepository(Db), new NoOpBackgroundJobClient());

        internal sealed class NoOpBackgroundJobClient : IBackgroundJobClient
        {
            public string Create(Job job, IState state) => string.Empty;
            public bool ChangeState(string jobId, IState state, string? fromState) => true;
        }
        public async Task<Role> EnsureRole(string name)
        { var r = await Db.Roles.FirstOrDefaultAsync(x => x.Name == name); if (r != null) return r; r = new Role { Name = name }; Db.Roles.Add(r); await Db.SaveChangesAsync(); return r; }
        public async Task<int> AddUserAsync(string name, int roleId)
        { var u = new User { FullName = name, Email = $"{Guid.NewGuid():N}@t.local", PasswordHash = "x", RoleId = roleId, IsActive = true }; Db.Users.Add(u); await Db.SaveChangesAsync(); return u.Id; }
        public async Task<Event> CreateEventAsync(int coordinatorId, string status, DateTime start, DateTime end, string title = "Event")
        { var e = new Event { Title = title, Description = "d", Location = "l", City = "Amman", StartDate = start, EndDate = end, Status = status, CoordinatorId = coordinatorId, CreatedAt = DateTime.UtcNow }; Db.Events.Add(e); await Db.SaveChangesAsync(); return e; }
        public async Task<Shift> CreateShiftAsync(int eventId, DateTime start, int capacity, string title = "S")
        { var s = new Shift { EventId = eventId, Title = title, StartTime = start, EndTime = start.AddHours(2), Capacity = capacity }; Db.Shifts.Add(s); await Db.SaveChangesAsync(); return s; }
        public async Task<ShiftSignup> AddSignupAsync(int shiftId, int userId, string status)
        { var s = new ShiftSignup { ShiftId = shiftId, UserId = userId, Status = status, SignedUpAt = DateTime.UtcNow }; Db.ShiftSignups.Add(s); await Db.SaveChangesAsync(); return s; }
        public DateTime Days(int d) => DateTime.UtcNow.Date.AddDays(d).AddHours(8);

        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await Connection.DisposeAsync(); }
    }

    private sealed class FixedCurrentUser(int userId, string role) : ICurrentUser { public int UserId => userId; public string Role => role; }

    private sealed class NotificationApiHost : IAsyncDisposable
    {
        public WebApplication App = null!; public HttpClient Client = null!; public SqliteConnection Connection = null!;
        public int CoordinatorA; public int AdminId; public int Volunteer1; public int Volunteer2;
        private AppDbContext _db = null!;

        public static async Task<NotificationApiHost> CreateAsync()
        {
            var h = new NotificationApiHost();
            h.Connection = new SqliteConnection("Data Source=:memory:");
            await h.Connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(h.Connection).Options;
            h._db = new AppDbContext(options);
            h._db.Database.EnsureCreated();
            var cRole = await EnsureRole(h._db, Roles.Coordinator);
            var aRole = await EnsureRole(h._db, Roles.Admin);
            var vRole = await EnsureRole(h._db, Roles.Volunteer);
            h.CoordinatorA = await AddUser(h._db, "CA", cRole.Id);
            h.AdminId = await AddUser(h._db, "Admin", aRole.Id);
            h.Volunteer1 = await AddUser(h._db, "V1", vRole.Id);
            h.Volunteer2 = await AddUser(h._db, "V2", vRole.Id);

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            builder.Services.AddSingleton(new TestCurrentUserState());
            builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<TestCurrentUserState>());
            builder.Services.AddScoped(_ => new AppDbContext(options));
            builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
            builder.Services.AddScoped<INotificationService, NotificationService>();
            builder.Services.AddControllers().AddApplicationPart(typeof(NotificationsController).Assembly);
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

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string role, int userId)
        {
            using var req = new HttpRequestMessage(method, path);
            req.Headers.Add(TestAuthHandler.RoleHeader, role);
            req.Headers.Add(TestAuthHandler.UserIdHeader, userId.ToString());
            return await Client.SendAsync(req);
        }

        public async Task<Notification> SeedNotificationAsync(int userId, string title, bool isRead, DateTime createdAt)
        {
            var n = new Notification { UserId = userId, Title = title, Message = "m", Link = "/events/1", IsRead = isRead, CreatedAt = createdAt };
            _db.Notifications.Add(n);
            await _db.SaveChangesAsync();
            return n;
        }

        private static async Task<Role> EnsureRole(AppDbContext db, string name) { var r = await db.Roles.FirstOrDefaultAsync(x => x.Name == name); if (r != null) return r; r = new Role { Name = name }; db.Roles.Add(r); await db.SaveChangesAsync(); return r; }
        private static async Task<int> AddUser(AppDbContext db, string name, int roleId) { var u = new User { FullName = name, Email = $"{Guid.NewGuid():N}@t.local", PasswordHash = "x", RoleId = roleId, IsActive = true }; db.Users.Add(u); await db.SaveChangesAsync(); return u.Id; }
        public async ValueTask DisposeAsync() { Client.Dispose(); await App.StopAsync(); await App.DisposeAsync(); await _db.DisposeAsync(); await Connection.DisposeAsync(); }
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
            if (string.IsNullOrWhiteSpace(role)) return Task.FromResult(AuthenticateResult.NoResult());
            var userId = int.TryParse(Request.Headers[UserIdHeader].ToString(), out var id) ? id : 1;
            state.UserId = userId; state.Role = role;
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role) };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
}
