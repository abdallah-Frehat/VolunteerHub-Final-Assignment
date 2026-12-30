using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.Tests;

public sealed class ShiftNoShowServiceTests
{
    [Fact]
    public async Task TransitionSignupToNoShowAsync_TransitionsApprovedSignupAfterShiftEnd_AndZeroesHours()
    {
        await using var db = CreateDbContext();
        var shiftEnd = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);
        var asOf = shiftEnd.AddMinutes(15);

        var (user, profile, shift, signup) = SeedScenario(
            db,
            status: ShiftSignupStatuses.Approved,
            checkInTime: null,
            hoursCredited: 4.5m,
            totalHours: 18m,
            shiftEndUtc: shiftEnd);

        var service = new ShiftNoShowService(db);

        await service.TransitionSignupToNoShowAsync(signup.Id, asOf);

        var updatedSignup = await db.ShiftSignups.SingleAsync(s => s.Id == signup.Id);
        var updatedProfile = await db.VolunteerProfiles.SingleAsync(p => p.Id == profile.Id);

        Assert.Equal(ShiftSignupStatuses.NoShow, updatedSignup.Status);
        Assert.Equal(0m, updatedSignup.HoursCredited);
        Assert.Equal(18m, updatedProfile.TotalHours);
        Assert.Equal(user.Id, updatedProfile.UserId);
        Assert.Equal(shift.Id, updatedSignup.ShiftId);
    }

    [Fact]
    public async Task TransitionSignupToNoShowAsync_ThrowsNotFound_WhenSignupDoesNotExist()
    {
        await using var db = CreateDbContext();
        var service = new ShiftNoShowService(db);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.TransitionSignupToNoShowAsync(999999, DateTime.UtcNow));
    }

    [Theory]
    [InlineData(ShiftSignupStatuses.Pending)]
    [InlineData("Attended")]
    [InlineData(ShiftSignupStatuses.NoShow)]
    public async Task TransitionSignupToNoShowAsync_ThrowsBadRequest_WhenStatusIsNotApproved(string status)
    {
        await using var db = CreateDbContext();
        var shiftEnd = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);

        var (_, _, _, signup) = SeedScenario(
            db,
            status: status,
            checkInTime: null,
            hoursCredited: 2m,
            totalHours: 10m,
            shiftEndUtc: shiftEnd);

        var service = new ShiftNoShowService(db);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.TransitionSignupToNoShowAsync(signup.Id, shiftEnd.AddMinutes(5)));
    }

    [Fact]
    public async Task TransitionSignupToNoShowAsync_ThrowsBadRequest_WhenCheckInTimeExists()
    {
        await using var db = CreateDbContext();
        var shiftEnd = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);

        var (_, _, _, signup) = SeedScenario(
            db,
            status: ShiftSignupStatuses.Approved,
            checkInTime: shiftEnd.AddMinutes(-30),
            hoursCredited: 3m,
            totalHours: 10m,
            shiftEndUtc: shiftEnd);

        var service = new ShiftNoShowService(db);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.TransitionSignupToNoShowAsync(signup.Id, shiftEnd.AddMinutes(10)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task TransitionSignupToNoShowAsync_ThrowsBadRequest_WhenShiftHasNotEndedYet(int minutesOffset)
    {
        await using var db = CreateDbContext();
        var shiftEnd = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);

        var (_, _, _, signup) = SeedScenario(
            db,
            status: ShiftSignupStatuses.Approved,
            checkInTime: null,
            hoursCredited: 0m,
            totalHours: 10m,
            shiftEndUtc: shiftEnd);

        var service = new ShiftNoShowService(db);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.TransitionSignupToNoShowAsync(signup.Id, shiftEnd.AddMinutes(minutesOffset)));
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"VolunteerHub_NoShowTests_{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    private static (User User, VolunteerProfile Profile, Shift Shift, ShiftSignup Signup) SeedScenario(
        AppDbContext db,
        string status,
        DateTime? checkInTime,
        decimal hoursCredited,
        decimal totalHours,
        DateTime shiftEndUtc)
    {
        var user = new User
        {
            FullName = "Test Volunteer",
            Email = $"volunteer_{Guid.NewGuid():N}@example.test",
            PasswordHash = "hashed-password"
        };
        db.Users.Add(user);
        db.SaveChanges();

        var profile = new VolunteerProfile
        {
            UserId = user.Id,
            TotalHours = totalHours
        };
        db.VolunteerProfiles.Add(profile);

        var shift = new Shift
        {
            Title = "Morning Shift",
            StartTime = shiftEndUtc.AddHours(-3),
            EndTime = shiftEndUtc
        };
        db.Shifts.Add(shift);
        db.SaveChanges();

        var signup = new ShiftSignup
        {
            ShiftId = shift.Id,
            UserId = user.Id,
            Status = status,
            CheckInTime = checkInTime,
            HoursCredited = hoursCredited
        };
        db.ShiftSignups.Add(signup);
        db.SaveChanges();

        return (user, profile, shift, signup);
    }
}