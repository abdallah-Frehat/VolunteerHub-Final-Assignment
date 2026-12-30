namespace VolunteerHub.Core.Entities;

// Status strings used by the ShiftSignup lifecycle. Keeping them in Core lets
// services and capacity rules share one convention without depending on Infra
public static class ShiftSignupStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
    public const string Attended = "Attended";
    public const string NoShow = "NoShow";
}

// Capacity is consumed by both Approved and Attended sign-ups: checking in
// must not free a place for another volunteer. Pending, Rejected, Cancelled
// and NoShow never consume a place.
public static class ShiftCapacityCalculator
{
    public static bool IsApproved(string? status) =>
        string.Equals(status, ShiftSignupStatuses.Approved, StringComparison.OrdinalIgnoreCase);

    public static bool OccupiesCapacity(string? status) =>
        IsApproved(status) ||
        string.Equals(status, ShiftSignupStatuses.Attended, StringComparison.OrdinalIgnoreCase);

    // Strictly Approved sign-ups (used for the ApprovedSignups DTO field).
    public static int CountApproved(IEnumerable<ShiftSignup> signups) =>
        signups.Count(signup => IsApproved(signup.Status));

    // Approved + Attended sign-ups (used for PlacesLeft and capacity checks).
    public static int CountOccupied(IEnumerable<ShiftSignup> signups) =>
        signups.Count(signup => OccupiesCapacity(signup.Status));

    // Callers pass the number of capacity-consuming sign-ups (Approved + Attended).
    public static int PlacesLeft(int capacity, int approvedSignups) =>
        Math.Max(0, capacity - Math.Max(0, approvedSignups));
}
