using VolunteerHub.Core.Entities;

namespace VolunteerHub.Tests;

public class ShiftCapacityTests
{
    [Fact]
    public void NoSignups_LeavesFullCapacity()
    {
        var signups = Array.Empty<ShiftSignup>();

        Assert.Equal(0, ShiftCapacityCalculator.CountApproved(signups));
        Assert.Equal(5, ShiftCapacityCalculator.PlacesLeft(5, 0));
    }

    [Theory]
    [InlineData(ShiftSignupStatuses.Pending)]
    [InlineData(ShiftSignupStatuses.Rejected)]
    [InlineData(ShiftSignupStatuses.Cancelled)]
    [InlineData(ShiftSignupStatuses.Attended)]
    [InlineData(ShiftSignupStatuses.NoShow)]
    public void NonApprovedStatuses_DoNotConsumePlaces(string status)
    {
        var signups = new[] { Signup(status) };

        var approved = ShiftCapacityCalculator.CountApproved(signups);

        Assert.Equal(0, approved);
        Assert.Equal(4, ShiftCapacityCalculator.PlacesLeft(4, approved));
    }

    [Fact]
    public void OneApprovedSignup_ConsumesOnePlace()
    {
        var approved = ShiftCapacityCalculator.CountApproved([Signup(ShiftSignupStatuses.Approved)]);

        Assert.Equal(1, approved);
        Assert.Equal(2, ShiftCapacityCalculator.PlacesLeft(3, approved));
    }

    [Fact]
    public void MultipleApprovedSignups_ConsumeMatchingPlaces()
    {
        var approved = ShiftCapacityCalculator.CountApproved(
        [
            Signup(ShiftSignupStatuses.Approved),
            Signup(ShiftSignupStatuses.Approved),
            Signup(ShiftSignupStatuses.Approved)
        ]);

        Assert.Equal(3, approved);
        Assert.Equal(2, ShiftCapacityCalculator.PlacesLeft(5, approved));
    }

    [Fact]
    public void FullShift_ReportsZeroPlaces()
    {
        Assert.Equal(0, ShiftCapacityCalculator.PlacesLeft(2, 2));
    }

    [Fact]
    public void OverfilledShift_NeverReportsNegativePlaces()
    {
        Assert.Equal(0, ShiftCapacityCalculator.PlacesLeft(2, 5));
    }

    [Fact]
    public void MixedStatuses_CountOnlyApproved()
    {
        var approved = ShiftCapacityCalculator.CountApproved(
        [
            Signup(ShiftSignupStatuses.Approved),
            Signup(ShiftSignupStatuses.Pending),
            Signup(ShiftSignupStatuses.Rejected),
            Signup(ShiftSignupStatuses.Cancelled),
            Signup(ShiftSignupStatuses.Attended),
            Signup(ShiftSignupStatuses.NoShow),
            Signup(ShiftSignupStatuses.Approved)
        ]);

        Assert.Equal(2, approved);
        Assert.Equal(1, ShiftCapacityCalculator.PlacesLeft(3, approved));
    }

    [Fact]
    public void ApprovedComparison_IsCaseInsensitive()
    {
        Assert.True(ShiftCapacityCalculator.IsApproved("approved"));
        Assert.True(ShiftCapacityCalculator.IsApproved("APPROVED"));
        Assert.False(ShiftCapacityCalculator.IsApproved("Pending"));
    }

    [Theory]
    [InlineData(ShiftSignupStatuses.Approved, true)]
    [InlineData(ShiftSignupStatuses.Attended, true)]
    [InlineData("attended", true)]
    [InlineData(ShiftSignupStatuses.Pending, false)]
    [InlineData(ShiftSignupStatuses.Rejected, false)]
    [InlineData(ShiftSignupStatuses.Cancelled, false)]
    [InlineData(ShiftSignupStatuses.NoShow, false)]
    public void OccupiesCapacity_OnlyForApprovedOrAttended(string status, bool expected)
    {
        Assert.Equal(expected, ShiftCapacityCalculator.OccupiesCapacity(status));
    }

    [Fact]
    public void CountOccupied_CountsApprovedAndAttended_AndFeedsPlacesLeft()
    {
        var signups = new[]
        {
            Signup(ShiftSignupStatuses.Approved),
            Signup(ShiftSignupStatuses.Attended),
            Signup(ShiftSignupStatuses.Attended),
            Signup(ShiftSignupStatuses.Pending),
            Signup(ShiftSignupStatuses.NoShow)
        };

        Assert.Equal(1, ShiftCapacityCalculator.CountApproved(signups));
        Assert.Equal(3, ShiftCapacityCalculator.CountOccupied(signups));
        Assert.Equal(1, ShiftCapacityCalculator.PlacesLeft(4, ShiftCapacityCalculator.CountOccupied(signups)));
    }

    private static ShiftSignup Signup(string status) => new() { Status = status };
}
