using System.Text;
using FluentValidation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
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
/// Relational tests using an isolated in-memory SQLite database. They exercise
/// the real EF Core repositories and services, not fake collections. SQLite is
/// not PostgreSQL; PostgreSQL-specific behavior is not claimed here.
/// </summary>
public sealed class ShiftTrackRelationalTests : IAsyncLifetime
{
    private const string Draft = "Draft";
    private const string Published = "Published";
    private const string Cancelled = "Cancelled";

    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private int _coordinatorId;
    private int _otherCoordinatorId;
    private int _adminId;
    private int _volunteerId;
    private int _volunteerRoleId;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        var coordinatorRole = await GetOrCreateRoleAsync(Roles.Coordinator);
        var adminRole = await GetOrCreateRoleAsync(Roles.Admin);
        var volunteerRole = await GetOrCreateRoleAsync(Roles.Volunteer);
        _volunteerRoleId = volunteerRole.Id;

        _coordinatorId = await AddUserAsync("Coordinator One", coordinatorRole.Id);
        _otherCoordinatorId = await AddUserAsync("Coordinator Two", coordinatorRole.Id);
        _adminId = await AddUserAsync("Admin One", adminRole.Id);
        _volunteerId = await AddUserAsync("Volunteer One", volunteerRole.Id);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    // ---------------------------------------------------------------- M61

    [Fact]
    public async Task M61_OwnerCreatesShift_AndItIsPersistedInsideEvent()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        var start = @event.StartDate.AddHours(2);
        var result = await shifts.CreateShiftAsync(
            @event.Id,
            new CreateShiftRequestDto(start, start.AddHours(3), 4, " Registration "));

        Assert.True(result.Id > 0);
        Assert.Equal(@event.Id, result.EventId);
        Assert.Equal("Registration", result.Title);
        Assert.Equal(4, result.Capacity);
        Assert.Equal(0, result.ApprovedSignups);
        Assert.Equal(4, result.PlacesLeft);

        var persisted = await _db.Shifts.SingleAsync(shift => shift.Id == result.Id);
        Assert.Equal(@event.Id, persisted.EventId);
        Assert.Equal("Registration", persisted.Title);
        Assert.Equal(4, persisted.Capacity);
    }

    [Fact]
    public async Task M61_NonPositiveCapacity_ReturnsBadRequest()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);
        var start = @event.StartDate.AddHours(1);

        await Assert.ThrowsAsync<ValidationException>(() =>
            shifts.CreateShiftAsync(
                @event.Id,
                new CreateShiftRequestDto(start, start.AddHours(2), 0)));

        Assert.False(await _db.Shifts.AnyAsync());
    }

    [Fact]
    public async Task M61_InvalidStartEndOrdering_ReturnsBadRequest()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);
        var start = @event.StartDate.AddHours(2);

        await Assert.ThrowsAsync<ValidationException>(() =>
            shifts.CreateShiftAsync(
                @event.Id,
                new CreateShiftRequestDto(start, start.AddHours(-1), 2)));

        Assert.False(await _db.Shifts.AnyAsync());
    }

    [Fact]
    public async Task M61_ShiftOutsideEventDates_ReturnsBadRequest()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            shifts.CreateShiftAsync(
                @event.Id,
                new CreateShiftRequestDto(
                    @event.StartDate.AddDays(-1),
                    @event.StartDate.AddHours(1),
                    3)));

        await Assert.ThrowsAsync<BadRequestException>(() =>
            shifts.CreateShiftAsync(
                @event.Id,
                new CreateShiftRequestDto(
                    @event.EndDate.AddHours(-1),
                    @event.EndDate.AddHours(2),
                    3)));

        Assert.False(await _db.Shifts.AnyAsync());
    }

    [Fact]
    public async Task M61_MissingEvent_ReturnsNotFound()
    {
        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            shifts.CreateShiftAsync(
                99999,
                new CreateShiftRequestDto(DaysFromNow(1), DaysFromNow(1).AddHours(2), 2)));
    }

    [Fact]
    public async Task M61_OtherCoordinator_ReturnsForbidden()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (_, shifts) = CreateServices(_otherCoordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            shifts.CreateShiftAsync(
                @event.Id,
                new CreateShiftRequestDto(
                    @event.StartDate.AddHours(1),
                    @event.StartDate.AddHours(2),
                    2)));

        Assert.False(await _db.Shifts.AnyAsync());
    }

    [Fact]
    public async Task M61_AdminCanCreateShift()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (_, shifts) = CreateServices(_adminId, Roles.Admin);

        var result = await shifts.CreateShiftAsync(
            @event.Id,
            new CreateShiftRequestDto(
                @event.StartDate.AddHours(1),
                @event.StartDate.AddHours(2),
                2));

        Assert.Equal(@event.Id, result.EventId);
    }

    [Fact]
    public void M61_RequestCannotCarryServerManagedOwnershipOrQrFields()
    {
        var propertyNames = typeof(CreateShiftRequestDto)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain("Id", propertyNames);
        Assert.DoesNotContain("EventId", propertyNames);
        Assert.DoesNotContain("CoordinatorId", propertyNames);
        Assert.DoesNotContain("QrToken", propertyNames);
        Assert.DoesNotContain("QrTokenExpiresAt", propertyNames);
        Assert.DoesNotContain("PreviousQrToken", propertyNames);
    }

    // ---------------------------------------------------------------- M62 / M64

    [Fact]
    public async Task M62_EventDetail_CountsOnlyApprovedSignups_AndReportsPlacesLeft()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(4));
        var mixed = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 4);
        var empty = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(6), 2);
        var full = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(12), 1);

        await CreateSignupAsync(mixed.Id, ShiftSignupStatuses.Approved);
        await CreateSignupAsync(mixed.Id, ShiftSignupStatuses.Approved);
        await CreateSignupAsync(mixed.Id, ShiftSignupStatuses.Pending);
        await CreateSignupAsync(mixed.Id, ShiftSignupStatuses.Rejected);
        await CreateSignupAsync(mixed.Id, ShiftSignupStatuses.Cancelled);
        await CreateSignupAsync(mixed.Id, ShiftSignupStatuses.Attended);
        await CreateSignupAsync(mixed.Id, ShiftSignupStatuses.NoShow);

        await CreateSignupAsync(full.Id, ShiftSignupStatuses.Approved);

        var (events, _) = CreateServices(_volunteerId, Roles.Volunteer);

        var detail = await events.GetEventByIdAsync(@event.Id);

        Assert.Equal(3, detail.Shifts.Count);

        var mixedDto = Assert.Single(detail.Shifts, shift => shift.Id == mixed.Id);
        Assert.Equal(2, mixedDto.ApprovedSignups);
        // ApprovedSignups counts only Approved, while PlacesLeft counts Approved + Attended.
        Assert.Equal(1, mixedDto.PlacesLeft);

        var emptyDto = Assert.Single(detail.Shifts, shift => shift.Id == empty.Id);
        Assert.Equal(0, emptyDto.ApprovedSignups);
        Assert.Equal(2, emptyDto.PlacesLeft);

        var fullDto = Assert.Single(detail.Shifts, shift => shift.Id == full.Id);
        Assert.Equal(1, fullDto.ApprovedSignups);
        Assert.Equal(0, fullDto.PlacesLeft);
    }

    [Fact]
    public async Task M62_OverfilledShift_NeverReturnsNegativePlaces()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 1);

        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (events, _) = CreateServices(_volunteerId, Roles.Volunteer);
        var detail = await events.GetEventByIdAsync(@event.Id);

        var dto = Assert.Single(detail.Shifts);
        Assert.Equal(2, dto.ApprovedSignups);
        Assert.Equal(0, dto.PlacesLeft);
    }

    // ---------------------------------------------------------------- M63

    [Fact]
    public async Task M63_DraftWithoutShifts_CannotBePublished()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (events, _) = CreateServices(_coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            events.PublishEventAsync(@event.Id));

        var persisted = await _db.Events.SingleAsync(item => item.Id == @event.Id);
        Assert.Equal(Draft, persisted.Status);
    }

    [Fact]
    public async Task M63_DraftWithShift_BecomesPublished_AndAppearsInPublicList()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);

        var (events, _) = CreateServices(_coordinatorId, Roles.Coordinator);
        var published = await events.PublishEventAsync(@event.Id);

        Assert.Equal(Published, published.Status);

        var persisted = await _db.Events.SingleAsync(item => item.Id == @event.Id);
        Assert.Equal(Published, persisted.Status);

        var publicPage = await events.GetVisibleEventsAsync(
            userId: null,
            role: Roles.Volunteer,
            page: 1,
            pageSize: 10);

        Assert.Contains(publicPage.Items, item => item.Id == @event.Id);
    }

    [Theory]
    [InlineData(Published)]
    [InlineData(Cancelled)]
    [InlineData("Completed")]
    public async Task M63_NonDraftEvent_CannotBePublishedAgain(string status)
    {
        var @event = await CreateEventAsync(_coordinatorId, status, DaysFromNow(1), DaysFromNow(3));
        await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);

        var (events, _) = CreateServices(_coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            events.PublishEventAsync(@event.Id));
    }

    [Fact]
    public async Task M63_OtherCoordinator_CannotPublish()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);

        var (events, _) = CreateServices(_otherCoordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            events.PublishEventAsync(@event.Id));
    }

    [Fact]
    public async Task M63_AdminCanPublishAnotherCoordinatorsDraft()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);

        var (events, _) = CreateServices(_adminId, Roles.Admin);
        var published = await events.PublishEventAsync(@event.Id);

        Assert.Equal(Published, published.Status);
    }

    // ---------------------------------------------------------------- M64

    [Fact]
    public async Task M64_DraftVisibility_RemainsOwnerAndAdminOnly()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);

        var (ownerEvents, _) = CreateServices(_coordinatorId, Roles.Coordinator);
        var (adminEvents, _) = CreateServices(_adminId, Roles.Admin);
        var (volunteerEvents, _) = CreateServices(_volunteerId, Roles.Volunteer);
        var (otherCoordinatorEvents, _) = CreateServices(_otherCoordinatorId, Roles.Coordinator);

        var ownerDetail = await ownerEvents.GetEventByIdAsync(@event.Id);
        var adminDetail = await adminEvents.GetEventByIdAsync(@event.Id);
        Assert.Equal(@event.Id, ownerDetail.Id);
        Assert.Equal(@event.Id, adminDetail.Id);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            volunteerEvents.GetEventByIdAsync(@event.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            otherCoordinatorEvents.GetEventByIdAsync(@event.Id));
    }

    [Fact]
    public async Task M64_MissingEvent_ReturnsNotFound()
    {
        var (events, _) = CreateServices(_volunteerId, Roles.Volunteer);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            events.GetEventByIdAsync(99999));
    }

    [Fact]
    public async Task M64_EventListStillReturnsPagedResults()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(2), DaysFromNow(3));

        var (events, _) = CreateServices(_volunteerId, Roles.Volunteer);
        var page = await events.GetVisibleEventsAsync(
            userId: _volunteerId,
            role: Roles.Volunteer,
            page: 1,
            pageSize: 10);

        Assert.Contains(page.Items, item => item.Id == @event.Id);
        Assert.All(page.Items, item => Assert.Empty(item.Shifts));
    }

    // ---------------------------------------------------------------- M65 deletion

    [Fact]
    public async Task M65_EventWithoutSignups_CanBeDeleted()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 2);

        var (events, _) = CreateServices(_coordinatorId, Roles.Coordinator);
        await events.DeleteEventAsync(@event.Id);

        Assert.False(await _db.Events.AnyAsync(item => item.Id == @event.Id));
        Assert.False(await _db.Shifts.AnyAsync(shift => shift.EventId == @event.Id));
    }

    [Theory]
    [InlineData(ShiftSignupStatuses.Pending)]
    [InlineData(ShiftSignupStatuses.Approved)]
    [InlineData(ShiftSignupStatuses.Rejected)]
    [InlineData(ShiftSignupStatuses.Cancelled)]
    [InlineData(ShiftSignupStatuses.Attended)]
    [InlineData(ShiftSignupStatuses.NoShow)]
    public async Task M65_EventWithAnySignup_CannotBeDeleted(string status)
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 2);
        var signup = await CreateSignupAsync(shift.Id, status);

        var (events, _) = CreateServices(_coordinatorId, Roles.Coordinator);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            events.DeleteEventAsync(@event.Id));

        Assert.Contains("cancel", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(await _db.Events.AnyAsync(item => item.Id == @event.Id));
        Assert.True(await _db.ShiftSignups.AnyAsync(item => item.Id == signup.Id));
    }

    [Fact]
    public async Task M65_OtherCoordinator_CannotDeleteEvent()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (events, _) = CreateServices(_otherCoordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            events.DeleteEventAsync(@event.Id));

        Assert.True(await _db.Events.AnyAsync(item => item.Id == @event.Id));
    }

    [Fact]
    public async Task M65_AdminCanDeleteAnotherCoordinatorsEventWithoutSignups()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var (events, _) = CreateServices(_adminId, Roles.Admin);

        await events.DeleteEventAsync(@event.Id);

        Assert.False(await _db.Events.AnyAsync(item => item.Id == @event.Id));
    }

    [Fact]
    public async Task M65_DeletingMissingEvent_ReturnsNotFound()
    {
        var (events, _) = CreateServices(_coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            events.DeleteEventAsync(99999));
    }

    // ---------------------------------------------------------------- M65 shrink

    [Fact]
    public async Task M65_PublishedShift_CanBeReducedExactlyToApprovedCount()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 4);

        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        var updated = await shifts.UpdateShiftAsync(
            shift.Id,
            new UpdateShiftRequestDto(shift.StartTime, shift.EndTime, 2));

        Assert.Equal(2, updated.Capacity);
        Assert.Equal(2, updated.ApprovedSignups);
        Assert.Equal(0, updated.PlacesLeft);
    }

    [Fact]
    public async Task M65_PublishedShift_CannotBeReducedBelowApprovedCount()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 4);

        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            shifts.UpdateShiftAsync(
                shift.Id,
                new UpdateShiftRequestDto(shift.StartTime, shift.EndTime, 1)));

        var persisted = await _db.Shifts.SingleAsync(item => item.Id == shift.Id);
        Assert.Equal(4, persisted.Capacity);
    }

    [Fact]
    public async Task M65_PublishedShift_CanIncreaseCapacity()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 2);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        var updated = await shifts.UpdateShiftAsync(
            shift.Id,
            new UpdateShiftRequestDto(shift.StartTime, shift.EndTime, 5));

        Assert.Equal(5, updated.Capacity);
        Assert.Equal(4, updated.PlacesLeft);
    }

    [Fact]
    public async Task M65_PendingSignups_DoNotRestrictPublishedShrink()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 2);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Pending);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Rejected);

        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        var updated = await shifts.UpdateShiftAsync(
            shift.Id,
            new UpdateShiftRequestDto(shift.StartTime, shift.EndTime, 1));

        Assert.Equal(1, updated.Capacity);
        Assert.Equal(1, updated.PlacesLeft);
    }

    [Fact]
    public async Task M65_DraftShift_IsNotSubjectToPublishedShrinkRule()
    {
        var @event = await CreateEventAsync(_coordinatorId, Draft, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 4);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        var updated = await shifts.UpdateShiftAsync(
            shift.Id,
            new UpdateShiftRequestDto(shift.StartTime, shift.EndTime, 1));

        Assert.Equal(1, updated.Capacity);
        Assert.Equal(0, updated.PlacesLeft);
    }

    [Fact]
    public async Task M65_OtherCoordinator_CannotShrinkShift()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 4);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (_, shifts) = CreateServices(_otherCoordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            shifts.UpdateShiftAsync(
                shift.Id,
                new UpdateShiftRequestDto(shift.StartTime, shift.EndTime, 2)));
    }

    [Fact]
    public async Task M65_AdminCanShrinkAnotherCoordinatorsShift()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 4);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (_, shifts) = CreateServices(_adminId, Roles.Admin);

        var updated = await shifts.UpdateShiftAsync(
            shift.Id,
            new UpdateShiftRequestDto(shift.StartTime, shift.EndTime, 1));

        Assert.Equal(1, updated.Capacity);
    }

    [Fact]
    public async Task M65_MissingShift_ReturnsNotFound()
    {
        var (_, shifts) = CreateServices(_coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            shifts.UpdateShiftAsync(
                99999,
                new UpdateShiftRequestDto(DaysFromNow(1), DaysFromNow(1).AddHours(2), 2)));
    }

    [Fact]
    public void M65_UpdateRequestCannotReassignEventOrQrFields()
    {
        var propertyNames = typeof(UpdateShiftRequestDto)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain("Id", propertyNames);
        Assert.DoesNotContain("EventId", propertyNames);
        Assert.DoesNotContain("CoordinatorId", propertyNames);
        Assert.DoesNotContain("QrToken", propertyNames);
        Assert.DoesNotContain("QrTokenExpiresAt", propertyNames);
        Assert.DoesNotContain("PreviousQrToken", propertyNames);
    }

    // ---------------------------------------------------------------- M66 show QR

    [Fact]
    public async Task M66_ShowQr_UsesOwnershipGuardForOwnerAdminAndOtherCoordinator()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);

        var ownerQr = CreateQrService(_coordinatorId, Roles.Coordinator);
        var adminQr = CreateQrService(_adminId, Roles.Admin);
        var otherQr = CreateQrService(_otherCoordinatorId, Roles.Coordinator);
        var volunteerQr = CreateQrService(_volunteerId, Roles.Volunteer);

        Assert.NotEmpty(await ownerQr.GetShiftQrAsync(shift.Id));
        Assert.NotEmpty(await adminQr.GetShiftQrAsync(shift.Id));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            otherQr.GetShiftQrAsync(shift.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            volunteerQr.GetShiftQrAsync(shift.Id));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            ownerQr.GetShiftQrAsync(99999));
    }

    // ---------------------------------------------------------------- M67 sign up

    [Fact]
    public async Task M67_VolunteerSignUp_CreatesPendingSignup()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);
        var (_, shifts) = CreateServices(_volunteerId, Roles.Volunteer);

        var created = await shifts.SignUpAsync(shift.Id, _volunteerId);

        Assert.True(created.Id > 0);
        Assert.Equal(shift.Id, created.ShiftId);
        Assert.Equal(_volunteerId, created.UserId);
        Assert.Equal(ShiftSignupStatuses.Pending, created.Status);

        var persisted = await _db.ShiftSignups.SingleAsync(item => item.Id == created.Id);
        Assert.Equal(ShiftSignupStatuses.Pending, persisted.Status);
    }

    [Fact]
    public async Task M67_DuplicateVolunteerSignUp_ThrowsConflict()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 3);
        var (_, shifts) = CreateServices(_volunteerId, Roles.Volunteer);

        await shifts.SignUpAsync(shift.Id, _volunteerId);

        await Assert.ThrowsAsync<ConflictException>(() =>
            shifts.SignUpAsync(shift.Id, _volunteerId));
    }

    // ---------------------------------------------------------------- M68 reject invalid sign-ups

    [Fact]
    public async Task M68_FullShift_RejectsSignUpWithConflict()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var shift = await CreateShiftAsync(@event.Id, @event.StartDate.AddHours(1), 1);
        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);

        var (_, shifts) = CreateServices(_volunteerId, Roles.Volunteer);

        await Assert.ThrowsAsync<ConflictException>(() =>
            shifts.SignUpAsync(shift.Id, _volunteerId));
    }

    [Fact]
    public async Task M68_AlreadyStartedShift_RejectsSignUpWithBadRequest()
    {
        var pastStart = DateTime.UtcNow.AddHours(-3);
        var @event = await CreateEventAsync(_coordinatorId, Published, DateTime.UtcNow.AddDays(-1), DaysFromNow(2));
        var shift = await CreateShiftAsync(@event.Id, pastStart, 3);

        var (_, shifts) = CreateServices(_volunteerId, Roles.Volunteer);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            shifts.SignUpAsync(shift.Id, _volunteerId));
    }

    [Fact]
    public async Task M68_OverlappingApprovedShift_RejectsSignUpWithConflict()
    {
        var @event = await CreateEventAsync(_coordinatorId, Published, DaysFromNow(1), DaysFromNow(3));
        var baseStart = @event.StartDate.AddHours(1);
        var approvedShift = await CreateShiftAsync(@event.Id, baseStart, 3, "Morning Shift");
        var overlappingShift = await CreateShiftAsync(@event.Id, baseStart.AddHours(1), 3, "Midday Shift");

        await CreateSignupAsync(approvedShift.Id, ShiftSignupStatuses.Approved, _volunteerId);

        var (_, shifts) = CreateServices(_volunteerId, Roles.Volunteer);

        await Assert.ThrowsAsync<ConflictException>(() =>
            shifts.SignUpAsync(overlappingShift.Id, _volunteerId));
    }

    // ---------------------------------------------------------------- helpers

    private ShiftQrService CreateQrService(int userId, string role)
    {
        var currentUser = new FixedCurrentUser(userId, role);
        var eventRepository = new EventRepository(_db);
        var ownershipGuard = new EventOwnershipGuard(eventRepository, currentUser);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Frontend:BaseUrl"] = "http://localhost:4200"
            })
            .Build();

        return new ShiftQrService(
            _db,
            new FakeQrCodeService(),
            configuration,
            ownershipGuard);
    }

    private (EventService Events, ShiftService Shifts) CreateServices(int userId, string role)
    {
        var currentUser = new FixedCurrentUser(userId, role);
        var eventRepository = new EventRepository(_db);
        var shiftRepository = new ShiftRepository(_db);
        var ownershipGuard = new EventOwnershipGuard(eventRepository, currentUser);

        var notificationDispatcher = new NoOpNotificationDispatcher();
        var reminderScheduler = new NoOpReminderScheduler();

        var events = new EventService(
            eventRepository,
            shiftRepository,
            currentUser,
            new CreateEventValidator(),
            new UpdateEventValidator(),
            ownershipGuard,
            notificationDispatcher);

        var shifts = new ShiftService(
            _db,
            shiftRepository,
            ownershipGuard,
            new CreateShiftRequestDtoValidator(),
            new UpdateShiftRequestDtoValidator(),
            notificationDispatcher,
            reminderScheduler);

        return (events, shifts);
    }
    private async Task<Role> GetOrCreateRoleAsync(string name)
    {
        var role = await _db.Roles.FirstOrDefaultAsync(item => item.Name == name);
        if (role is not null)
        {
            return role;
        }

        role = new Role { Name = name };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        return role;
    }

    private async Task<int> AddUserAsync(string fullName, int roleId)
    {
        var user = new User
        {
            FullName = fullName,
            Email = $"{Guid.NewGuid():N}@example.test",
            PasswordHash = "not-used",
            RoleId = roleId
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<Event> CreateEventAsync(
        int coordinatorId,
        string status,
        DateTime start,
        DateTime end)
    {
        var @event = new Event
        {
            Title = "Test Event",
            Description = "Test event description",
            Location = "Test location",
            City = "Amman",
            StartDate = start,
            EndDate = end,
            Status = status,
            CoordinatorId = coordinatorId,
            CreatedAt = DateTime.UtcNow
        };

        _db.Events.Add(@event);
        await _db.SaveChangesAsync();
        return @event;
    }

    private async Task<Shift> CreateShiftAsync(
        int eventId,
        DateTime start,
        int capacity,
        string title = "Test Shift")
    {
        var shift = new Shift
        {
            EventId = eventId,
            Title = title,
            StartTime = start,
            EndTime = start.AddHours(2),
            Capacity = capacity
        };

        _db.Shifts.Add(shift);
        await _db.SaveChangesAsync();
        return shift;
    }

    private async Task<ShiftSignup> CreateSignupAsync(
        int shiftId,
        string status,
        int? userId = null)
    {
        var resolvedUserId = userId ?? await AddUserAsync("Volunteer", _volunteerRoleId);

        var signup = new ShiftSignup
        {
            ShiftId = shiftId,
            UserId = resolvedUserId,
            Status = status,
            SignedUpAt = DateTime.UtcNow
        };

        _db.ShiftSignups.Add(signup);
        await _db.SaveChangesAsync();
        return signup;
    }

    private static DateTime DaysFromNow(int days) =>
        DateTime.UtcNow.Date.AddDays(days).AddHours(8);

    private sealed class FixedCurrentUser(int userId, string role) : ICurrentUser
    {
        public int UserId => userId;
        public string Role => role;
    }

    private sealed class FakeQrCodeService : IQrCodeService
    {
        public byte[] GeneratePng(string payload, int pixelsPerModule = 10) =>
            Encoding.UTF8.GetBytes(payload);
    }
    [Fact]
    public async Task ApproveSignup_PendingValidRequest_ApprovesAndSetsDecisionAt()
    {
        var coordinatorRole = await GetOrCreateRoleAsync(Roles.Coordinator);
        var coordinatorId = await AddUserAsync("Coordinator", coordinatorRole.Id);
        var (_, shifts) = CreateServices(coordinatorId, Roles.Coordinator);

        var ev = await CreateEventAsync(
            coordinatorId,
            "Published",
            DaysFromNow(2),
            DaysFromNow(3));
        var shift = await CreateShiftAsync(ev.Id, DaysFromNow(2).AddHours(1), capacity: 2);
        var signup = await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Pending);

        var result = await shifts.ApproveSignupAsync(signup.Id);

        Assert.Equal(ShiftSignupStatuses.Approved, result.Status);

        var persisted = await _db.ShiftSignups.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == signup.Id);

        Assert.NotNull(persisted);
        Assert.Equal(ShiftSignupStatuses.Approved, persisted!.Status);
        Assert.NotNull(persisted.DecisionAt);
    }

    [Fact]
    public async Task ApproveSignup_WhenShiftAlreadyAtCapacity_ThrowsConflict()
    {
        var coordinatorRole = await GetOrCreateRoleAsync(Roles.Coordinator);
        var coordinatorId = await AddUserAsync("Coordinator", coordinatorRole.Id);
        var (_, shifts) = CreateServices(coordinatorId, Roles.Coordinator);

        var ev = await CreateEventAsync(
            coordinatorId,
            "Published",
            DaysFromNow(4),
            DaysFromNow(5));
        var shift = await CreateShiftAsync(ev.Id, DaysFromNow(4).AddHours(1), capacity: 1);

        await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Approved);
        var pendingSignup = await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Pending);

        await Assert.ThrowsAsync<ConflictException>(() => shifts.ApproveSignupAsync(pendingSignup.Id));

        var persisted = await _db.ShiftSignups.AsNoTracking()
            .FirstAsync(item => item.Id == pendingSignup.Id);
        Assert.Equal(ShiftSignupStatuses.Pending, persisted.Status);
    }

    [Fact]
    public async Task ApproveSignup_WhenVolunteerHasOverlappingApprovedShift_ThrowsConflict()
    {
        var coordinatorRole = await GetOrCreateRoleAsync(Roles.Coordinator);
        var coordinatorId = await AddUserAsync("Coordinator", coordinatorRole.Id);
        var volunteerRole = await GetOrCreateRoleAsync(Roles.Volunteer);
        var volunteerId = await AddUserAsync("Volunteer", volunteerRole.Id);
        var (_, shifts) = CreateServices(coordinatorId, Roles.Coordinator);

        var ev = await CreateEventAsync(
            coordinatorId,
            "Published",
            DaysFromNow(6),
            DaysFromNow(8));

        var start = DaysFromNow(6).AddHours(2);
        var firstShift = new Shift
        {
            EventId = ev.Id,
            Title = "Shift A",
            StartTime = start,
            EndTime = start.AddHours(3),
            Capacity = 5
        };
        var secondShift = new Shift
        {
            EventId = ev.Id,
            Title = "Shift B",
            StartTime = start.AddHours(1),
            EndTime = start.AddHours(4),
            Capacity = 5
        };

        _db.Shifts.AddRange(firstShift, secondShift);
        await _db.SaveChangesAsync();

        await CreateSignupAsync(firstShift.Id, ShiftSignupStatuses.Approved, volunteerId);
        var overlappingPending = await CreateSignupAsync(secondShift.Id, ShiftSignupStatuses.Pending, volunteerId);

        await Assert.ThrowsAsync<ConflictException>(() => shifts.ApproveSignupAsync(overlappingPending.Id));
    }

    [Fact]
    public async Task ApproveSignup_WhenSignupIsNotPending_ThrowsBadRequest()
    {
        var coordinatorRole = await GetOrCreateRoleAsync(Roles.Coordinator);
        var coordinatorId = await AddUserAsync("Coordinator", coordinatorRole.Id);
        var (_, shifts) = CreateServices(coordinatorId, Roles.Coordinator);

        var ev = await CreateEventAsync(
            coordinatorId,
            "Published",
            DaysFromNow(9),
            DaysFromNow(10));
        var shift = await CreateShiftAsync(ev.Id, DaysFromNow(9).AddHours(1), capacity: 3);
        var rejectedSignup = await CreateSignupAsync(shift.Id, ShiftSignupStatuses.Rejected);

        // M73: illegal state transitions return 400.
        await Assert.ThrowsAsync<BadRequestException>(() => shifts.ApproveSignupAsync(rejectedSignup.Id));
    }

    [Fact]
    public async Task ApproveSignup_WhenSignupDoesNotExist_ThrowsNotFound()
    {
        var coordinatorRole = await GetOrCreateRoleAsync(Roles.Coordinator);
        var coordinatorId = await AddUserAsync("Coordinator", coordinatorRole.Id);
        var (_, shifts) = CreateServices(coordinatorId, Roles.Coordinator);

        await Assert.ThrowsAsync<NotFoundException>(() => shifts.ApproveSignupAsync(999_999));
    }

}