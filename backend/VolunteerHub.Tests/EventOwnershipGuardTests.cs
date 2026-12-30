using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.Tests;

public class EventOwnershipGuardTests
{
    private const int EventId = 10;
    private const int CallerId = 1;

    [Fact]
    public async Task Admin_CanAccessEventOwnedByAnotherCoordinator()
    {
        var loadedEvent = CreateEvent(coordinatorId: 2);
        var guard = CreateGuard(loadedEvent, CallerId, Roles.Admin);

        var result = await guard.EnsureOwnerAsync(EventId);

        Assert.Same(loadedEvent, result);
    }

    [Fact]
    public async Task Admin_ReceivesNotFound_ForNonexistentEvent()
    {
        var guard = CreateGuard(null, CallerId, Roles.Admin);

        await Assert.ThrowsAsync<NotFoundException>(() => guard.EnsureOwnerAsync(EventId));
    }

    [Fact]
    public async Task Coordinator_CanAccessOwnEvent()
    {
        var loadedEvent = CreateEvent(coordinatorId: CallerId);
        var guard = CreateGuard(loadedEvent, CallerId, Roles.Coordinator);

        var result = await guard.EnsureOwnerAsync(EventId);

        Assert.Same(loadedEvent, result);
    }

    [Fact]
    public async Task Coordinator_ReceivesForbidden_ForAnotherCoordinatorsEvent()
    {
        var loadedEvent = CreateEvent(coordinatorId: 2);
        var guard = CreateGuard(loadedEvent, CallerId, Roles.Coordinator);

        await Assert.ThrowsAsync<ForbiddenException>(() => guard.EnsureOwnerAsync(EventId));
    }

    [Fact]
    public async Task Coordinator_ReceivesNotFound_ForNonexistentEvent()
    {
        var guard = CreateGuard(null, CallerId, Roles.Coordinator);

        await Assert.ThrowsAsync<NotFoundException>(() => guard.EnsureOwnerAsync(EventId));
    }

    [Fact]
    public async Task UnsupportedRole_ReceivesForbidden()
    {
        var loadedEvent = CreateEvent(coordinatorId: CallerId);
        var guard = CreateGuard(loadedEvent, CallerId, Roles.Volunteer);

        await Assert.ThrowsAsync<ForbiddenException>(() => guard.EnsureOwnerAsync(EventId));
    }

    [Fact]
    public async Task InvalidIdentity_ReceivesUnauthorized()
    {
        var guard = new EventOwnershipGuard(
            new FakeEventRepository(CreateEvent(CallerId)),
            new ThrowingCurrentUser());

        await Assert.ThrowsAsync<UnauthorizedException>(() => guard.EnsureOwnerAsync(EventId));
    }

    [Fact]
    public async Task Guard_ReturnsSameLoadedEvent_WithoutSecondRepositoryLookup()
    {
        var loadedEvent = CreateEvent(coordinatorId: CallerId);
        var repository = new CountingEventRepository(loadedEvent);
        var guard = new EventOwnershipGuard(
            repository,
            new FakeCurrentUser(CallerId, Roles.Coordinator));

        var result = await guard.EnsureOwnerAsync(EventId);

        Assert.Same(loadedEvent, result);
        Assert.Equal(1, repository.CallCount);
    }

    private static Event CreateEvent(int coordinatorId) => new()
    {
        Id = EventId,
        Title = "Test event",
        CoordinatorId = coordinatorId
    };

    private static IEventOwnershipGuard CreateGuard(Event? loadedEvent, int userId, string role) =>
        new EventOwnershipGuard(
            new FakeEventRepository(loadedEvent),
            new FakeCurrentUser(userId, role));

    private sealed class FakeEventRepository(Event? @event) : IEventRepository
    {
        public Task<Event?> GetByIdAsync(int id) => Task.FromResult(@event);

        public Task<(List<Event> Items, int Total)> GetVisibleEventsAsync(
            int? userId,
            string? role,
            int page,
            int pageSize,
            string? search = null,
            string? city = null,
            int? skillId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sortBy = null,
            string? sortDir = null,
            string? status = null,
            bool? mine = null) =>
            Task.FromResult((new List<Event>(), 0));

        public Task<List<Skill>> GetSkillsByIdsAsync(IEnumerable<int> skillIds) =>
            Task.FromResult(new List<Skill>());

        public Task AddAsync(Event newEvent) => Task.CompletedTask;

        public Task<bool> HasAnySignupsAsync(int eventId) => Task.FromResult(false);

        public Task<IReadOnlyCollection<int>> CancelOpenSignupsForEventAsync(int eventId, DateTime decisionAt) =>
            Task.FromResult<IReadOnlyCollection<int>>(Array.Empty<int>());

        public Task DeleteAsync(Event @event) => Task.CompletedTask;

        public Task SaveChangesAsync() => Task.CompletedTask;
    }

    private sealed class CountingEventRepository(Event? @event) : IEventRepository
    {
        public int CallCount { get; private set; }

        public Task<Event?> GetByIdAsync(int id)
        {
            CallCount++;
            return Task.FromResult(@event);
        }

        public Task<(List<Event> Items, int Total)> GetVisibleEventsAsync(
            int? userId,
            string? role,
            int page,
            int pageSize,
            string? search = null,
            string? city = null,
            int? skillId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sortBy = null,
            string? sortDir = null,
            string? status = null,
            bool? mine = null) =>
            Task.FromResult((new List<Event>(), 0));

        public Task<List<Skill>> GetSkillsByIdsAsync(IEnumerable<int> skillIds) =>
            Task.FromResult(new List<Skill>());

        public Task AddAsync(Event newEvent) => Task.CompletedTask;

        public Task<bool> HasAnySignupsAsync(int eventId) => Task.FromResult(false);

        public Task<IReadOnlyCollection<int>> CancelOpenSignupsForEventAsync(int eventId, DateTime decisionAt) =>
            Task.FromResult<IReadOnlyCollection<int>>(Array.Empty<int>());

        public Task DeleteAsync(Event @event) => Task.CompletedTask;

        public Task SaveChangesAsync() => Task.CompletedTask;
    }

    private sealed class FakeCurrentUser(int userId, string role) : ICurrentUser
    {
        public int UserId => userId;

        public string Role => role;
    }

    private sealed class ThrowingCurrentUser : ICurrentUser
    {
        public int UserId => throw new UnauthorizedException("Invalid or missing user ID claim.");

        public string Role => throw new UnauthorizedException("Invalid or missing role claim.");
    }
}