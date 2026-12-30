using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repositories;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Service;
using VolunteerHub.Core.Services;

namespace VolunteerHub.Tests;

/// <summary>
/// Focused relational tests for M67-M76 gaps found during the signups-track audit.
/// Uses isolated in-memory SQLite (real EF services/repos). SQLite is not PostgreSQL;
/// PostgreSQL-only concurrency/locking behavior is not claimed proven here.
/// </summary>
public sealed class SignupLifecycleM67M76Tests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private int _coordinatorA;
    private int _coordinatorB;
    private int _adminId;
    private int _volunteer1;
    private int _volunteer2;
    private int _volunteerRoleId;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        var coordRole = await EnsureRole(Roles.Coordinator);
        var adminRole = await EnsureRole(Roles.Admin);
        var volRole = await EnsureRole(Roles.Volunteer);
        _volunteerRoleId = volRole.Id;
        _coordinatorA = await AddUser("Coord A", coordRole.Id);
        _coordinatorB = await AddUser("Coord B", coordRole.Id);
        _adminId = await AddUser("Admin", adminRole.Id);
        _volunteer1 = await AddUser("Vol One", volRole.Id);
        _volunteer2 = await AddUser("Vol Two", volRole.Id);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    // ---------------- M67 event-status gate (persisted Event.Status)

    [Fact]
    public async Task M67_Signup_AllowedOnlyForPublishedEvent()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(1), Days(3));
        var shift = await CreateShift(ev.Id, ev.StartDate.AddHours(1), 5);
        var (_, shifts) = Services(_volunteer1, Roles.Volunteer);

        var dto = await shifts.SignUpAsync(shift.Id, _volunteer1);

        Assert.Equal(ShiftSignupStatuses.Pending, dto.Status);
        Assert.Equal(_volunteer1, dto.UserId);
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Cancelled")]
    [InlineData("Completed")]
    public async Task M67_Signup_RejectedForNonPublishedEventStatus(string status)
    {
        // Future shift on purpose: Completed must fail because of Event status,
        // not because the shift already started.
        var start = Days(2);
        var ev = await CreateEvent(_coordinatorA, status, start, Days(4));
        var shift = await CreateShift(ev.Id, start.AddHours(1), 5);
        Assert.True(shift.StartTime > DateTime.UtcNow);

        var (_, shifts) = Services(_volunteer1, Roles.Volunteer);
        var ex = await Assert.ThrowsAsync<BadRequestException>(() => shifts.SignUpAsync(shift.Id, _volunteer1));
        Assert.Contains("Published", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(await _db.ShiftSignups.AnyAsync());
    }

    [Fact]
    public async Task M67_DuplicateSignup_ReturnsConflict_FromUniqueIndexPath()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(1), Days(3));
        var shift = await CreateShift(ev.Id, ev.StartDate.AddHours(1), 5);
        var (_, shifts) = Services(_volunteer1, Roles.Volunteer);
        await shifts.SignUpAsync(shift.Id, _volunteer1);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => shifts.SignUpAsync(shift.Id, _volunteer1));
        Assert.Contains("already signed up", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await _db.ShiftSignups.CountAsync());
    }

    // ---------------- M70 approve re-checks

    [Fact]
    public async Task M70_Approve_RechecksCapacity_AndOverlap()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(2), Days(4));
        var shift = await CreateShift(ev.Id, ev.StartDate.AddHours(1), 1);
        var fullPending = await AddSignup(shift.Id, _volunteer1, ShiftSignupStatuses.Pending);
        await AddSignup(shift.Id, _volunteer2, ShiftSignupStatuses.Approved); // fills capacity

        var (_, shifts) = Services(_coordinatorA, Roles.Coordinator);
        await Assert.ThrowsAsync<ConflictException>(() => shifts.ApproveSignupAsync(fullPending.Id));
        var persisted = await _db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == fullPending.Id);
        Assert.Equal(ShiftSignupStatuses.Pending, persisted.Status);

        // overlap re-check
        var a = await CreateShift(ev.Id, ev.StartDate.AddHours(5), 5, "A");
        var b = await CreateShift(ev.Id, ev.StartDate.AddHours(6), 5, "B"); // overlaps A
        await AddSignup(a.Id, _volunteer1, ShiftSignupStatuses.Approved);
        var pendingOverlap = await AddSignup(b.Id, _volunteer1, ShiftSignupStatuses.Pending);
        await Assert.ThrowsAsync<ConflictException>(() => shifts.ApproveSignupAsync(pendingOverlap.Id));
    }

    // ---------------- M71 reject reason persisted + returned

    [Fact]
    public async Task M71_Reject_StoresReason_AndReturnsIt()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(2), Days(4));
        var shift = await CreateShift(ev.Id, ev.StartDate.AddHours(1), 5);
        var pending = await AddSignup(shift.Id, _volunteer1, ShiftSignupStatuses.Pending);
        var (_, shifts) = Services(_coordinatorA, Roles.Coordinator);

        var result = await shifts.RejectSignupAsync(pending.Id, "  Not a fit  ");

        Assert.Equal(ShiftSignupStatuses.Rejected, result.Status);
        Assert.Equal("Not a fit", result.DecisionReason);
        var persisted = await _db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == pending.Id);
        Assert.Equal(ShiftSignupStatuses.Rejected, persisted.Status);
        Assert.Equal("Not a fit", persisted.DecisionReason);
        Assert.NotNull(persisted.DecisionAt);
    }

    // ---------------- M72 cancellation rules

    [Fact]
    public async Task M72_Cancel_OwnPendingOrApproved_AllowedUpTo24Hours_FreesCapacity()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(2), Days(4));
        var shift = await CreateShift(ev.Id, DateTime.UtcNow.AddHours(30), 1); // >24h
        var approved = await AddSignup(shift.Id, _volunteer1, ShiftSignupStatuses.Approved);
        var (_, shifts) = Services(_volunteer1, Roles.Volunteer);

        var cancelled = await shifts.CancelSignupAsync(approved.Id, _volunteer1);
        Assert.Equal(ShiftSignupStatuses.Cancelled, cancelled.Status);

        // place freed
        Assert.Equal(1, ShiftCapacityCalculator.PlacesLeft(shift.Capacity,
            await _db.ShiftSignups.CountAsync(s => s.ShiftId == shift.Id && s.Status == ShiftSignupStatuses.Approved)));
    }

    [Fact]
    public async Task M72_Cancel_LessThan24Hours_Returns400_Exactly24HoursBoundary_Allowed()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(2), Days(4));
        var shiftSoon = await CreateShift(ev.Id, DateTime.UtcNow.AddHours(23), 2);
        var signupSoon = await AddSignup(shiftSoon.Id, _volunteer1, ShiftSignupStatuses.Pending);
        var (_, shifts) = Services(_volunteer1, Roles.Volunteer);
        await Assert.ThrowsAsync<BadRequestException>(() => shifts.CancelSignupAsync(signupSoon.Id, _volunteer1));

        // Exactly/boundary: service allows when (StartTime - now) is NOT less than 24h.
        // Use a small cushion to avoid millisecond flake; this still proves >=24h is allowed.
        var shiftBoundary = await CreateShift(ev.Id, DateTime.UtcNow.AddHours(24).AddSeconds(10), 2, "Boundary");
        var signupBoundary = await AddSignup(shiftBoundary.Id, _volunteer1, ShiftSignupStatuses.Pending);
        var result = await shifts.CancelSignupAsync(signupBoundary.Id, _volunteer1);
        Assert.Equal(ShiftSignupStatuses.Cancelled, result.Status);
    }

    [Fact]
    public async Task M72_CannotCancelOtherVolunteer_OrFinalStates()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(2), Days(4));
        var shift = await CreateShift(ev.Id, DateTime.UtcNow.AddHours(30), 5);
        var other = await AddSignup(shift.Id, _volunteer2, ShiftSignupStatuses.Pending);
        var (_, shifts) = Services(_volunteer1, Roles.Volunteer);
        await Assert.ThrowsAsync<ForbiddenException>(() => shifts.CancelSignupAsync(other.Id, _volunteer1));

        var rejected = await AddSignup(shift.Id, _volunteer1, ShiftSignupStatuses.Rejected);
        await Assert.ThrowsAsync<BadRequestException>(() => shifts.CancelSignupAsync(rejected.Id, _volunteer1));
    }

    // ---------------- M73 central state machine / illegal transitions

    [Theory]
    [InlineData(ShiftSignupStatuses.Rejected)]
    [InlineData(ShiftSignupStatuses.Cancelled)]
    [InlineData(ShiftSignupStatuses.Attended)]
    [InlineData(ShiftSignupStatuses.NoShow)]
    public async Task M73_FinalStates_CannotBeTransitioned(string finalStatus)
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(2), Days(4));
        var shift = await CreateShift(ev.Id, DateTime.UtcNow.AddHours(30), 5);
        var signup = await AddSignup(shift.Id, _volunteer1, finalStatus);
        var (_, asCoord) = Services(_coordinatorA, Roles.Coordinator);
        var (_, asVol) = Services(_volunteer1, Roles.Volunteer);

        await Assert.ThrowsAsync<BadRequestException>(() => asCoord.ApproveSignupAsync(signup.Id));
        await Assert.ThrowsAsync<BadRequestException>(() => asCoord.RejectSignupAsync(signup.Id, "x"));
        await Assert.ThrowsAsync<BadRequestException>(() => asVol.CancelSignupAsync(signup.Id, _volunteer1));
    }

    // ---------------- M74 cancel event

    [Fact]
    public async Task M74_CancelEvent_CancelsOpenSignups_KeepsFinalStates_EnforcesOwnership()
    {
        var ev = await CreateEvent(_coordinatorA, "Published", Days(2), Days(4));
        var shift = await CreateShift(ev.Id, ev.StartDate.AddHours(1), 10);
        var pending = await AddSignup(shift.Id, _volunteer1, ShiftSignupStatuses.Pending);
        var approved = await AddSignup(shift.Id, _volunteer2, ShiftSignupStatuses.Approved);
        var shift2 = await CreateShift(ev.Id, ev.StartDate.AddHours(4), 10, "S2");
        var v3 = await AddUser("V3", _volunteerRoleId);
        var rejected = await AddSignup(shift2.Id, v3, ShiftSignupStatuses.Rejected);

        var (eventsOther, _) = Services(_coordinatorB, Roles.Coordinator);
        await Assert.ThrowsAsync<ForbiddenException>(() => eventsOther.CancelEventAsync(ev.Id));

        var (eventsOwner, _) = Services(_coordinatorA, Roles.Coordinator);
        var result = await eventsOwner.CancelEventAsync(ev.Id);

        Assert.Equal("Cancelled", result.Status);
        Assert.Equal(ShiftSignupStatuses.Cancelled, (await _db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == pending.Id)).Status);
        Assert.Equal(ShiftSignupStatuses.Cancelled, (await _db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == approved.Id)).Status);
        Assert.Equal(ShiftSignupStatuses.Rejected, (await _db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == rejected.Id)).Status);
    }

    [Fact]
    public async Task M74_CancelEvent_InvalidStatus_ThrowsConflict()
    {
        var ev = await CreateEvent(_coordinatorA, "Completed", Days(-2), Days(-1));
        var (events, _) = Services(_coordinatorA, Roles.Coordinator);
        await Assert.ThrowsAsync<ConflictException>(() => events.CancelEventAsync(ev.Id));
    }

    // ---------------- M76 coordinator scoping

    [Fact]
    public async Task M76_CoordinatorSeesOnlyOwnEventVolunteers_AdminSeesAll()
    {
        // A owns event with volunteer1; B owns event with volunteer2; volunteer1 also in B's event? no - keep isolated
        var evA = await CreateEvent(_coordinatorA, "Published", Days(1), Days(2));
        var shiftA = await CreateShift(evA.Id, evA.StartDate.AddHours(1), 5);
        await AddSignup(shiftA.Id, _volunteer1, ShiftSignupStatuses.Pending);
        // volunteer1 has a second signup in A's event (different shift) -> should not duplicate
        var shiftA2 = await CreateShift(evA.Id, evA.StartDate.AddHours(4), 5, "A2");
        await AddSignup(shiftA2.Id, _volunteer1, ShiftSignupStatuses.Approved);

        var evB = await CreateEvent(_coordinatorB, "Published", Days(1), Days(2));
        var shiftB = await CreateShift(evB.Id, evB.StartDate.AddHours(1), 5);
        await AddSignup(shiftB.Id, _volunteer2, ShiftSignupStatuses.Pending);

        var coordAService = new VolunteerService(new VolunteerRepository(_db));
        var aList = await coordAService.GetPageAsync(null, null, null, 1, 20, coordinatorScopeUserId: _coordinatorA);
        Assert.Single(aList.Items);
        Assert.Equal(_volunteer1, aList.Items[0].UserId);

        var bList = await coordAService.GetPageAsync(null, null, null, 1, 20, coordinatorScopeUserId: _coordinatorB);
        Assert.Single(bList.Items);
        Assert.Equal(_volunteer2, bList.Items[0].UserId);

        var adminList = await coordAService.GetPageAsync(null, null, null, 1, 20, coordinatorScopeUserId: null);
        Assert.Contains(adminList.Items, i => i.UserId == _volunteer1);
        Assert.Contains(adminList.Items, i => i.UserId == _volunteer2);

        // detail scoped
        await Assert.ThrowsAsync<NotFoundException>(() => coordAService.GetByIdAsync(_volunteer2, coordinatorScopeUserId: _coordinatorA));
        var ok = await coordAService.GetByIdAsync(_volunteer1, coordinatorScopeUserId: _coordinatorA);
        Assert.Equal(_volunteer1, ok.UserId);
    }

    // ---------------- helpers

    private (EventService Events, ShiftService Shifts) Services(int userId, string role)
    {
        var currentUser = new FixedCurrentUser(userId, role);
        var eventRepo = new EventRepository(_db);
        var shiftRepo = new ShiftRepository(_db);
        var guard = new EventOwnershipGuard(eventRepo, currentUser);
        var dispatcher = new NoOpNotificationDispatcher();
        var scheduler = new NoOpReminderScheduler();
        var events = new EventService(eventRepo, shiftRepo, currentUser, new CreateEventValidator(), new UpdateEventValidator(), guard, dispatcher);
        var shifts = new ShiftService(_db, shiftRepo, guard, new CreateShiftRequestDtoValidator(), new UpdateShiftRequestDtoValidator(), dispatcher, scheduler);
        return (events, shifts);
    }

    private async Task<Role> EnsureRole(string name)
    {
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Name == name);
        if (role != null) return role;
        role = new Role { Name = name };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        return role;
    }

    private async Task<int> AddUser(string name, int roleId)
    {
        var user = new User { FullName = name, Email = $"{Guid.NewGuid():N}@test.local", PasswordHash = "x", RoleId = roleId, IsActive = true };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<Event> CreateEvent(int coordinatorId, string status, DateTime start, DateTime end)
    {
        var ev = new Event { Title = "Event", Description = "d", Location = "loc", City = "Amman", StartDate = start, EndDate = end, Status = status, CoordinatorId = coordinatorId, CreatedAt = DateTime.UtcNow };
        _db.Events.Add(ev);
        await _db.SaveChangesAsync();
        return ev;
    }

    private async Task<Shift> CreateShift(int eventId, DateTime start, int capacity, string title = "Shift")
    {
        var shift = new Shift { EventId = eventId, Title = title, StartTime = start, EndTime = start.AddHours(2), Capacity = capacity };
        _db.Shifts.Add(shift);
        await _db.SaveChangesAsync();
        return shift;
    }

    private async Task<ShiftSignup> AddSignup(int shiftId, int userId, string status)
    {
        var signup = new ShiftSignup { ShiftId = shiftId, UserId = userId, Status = status, SignedUpAt = DateTime.UtcNow };
        _db.ShiftSignups.Add(signup);
        await _db.SaveChangesAsync();
        return signup;
    }

    private static DateTime Days(int days) => DateTime.UtcNow.Date.AddDays(days).AddHours(8);

    private sealed class FixedCurrentUser(int userId, string role) : ICurrentUser
    {
        public int UserId => userId;
        public string Role => role;
    }
}
