using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Repositry;

public interface IShiftRepository
{
    Task<Shift?> GetByIdAsync(int id);
    Task AddAsync(Shift shift);
    Task SaveChangesAsync();
    // Strictly Approved sign-ups (DTO reporting).
    Task<int> CountApprovedAsync(int shiftId);
    Task<IReadOnlyDictionary<int, int>> GetApprovedCountsAsync(IReadOnlyCollection<int> shiftIds);

    // Capacity-consuming sign-ups: Approved + Attended.
    Task<int> CountOccupiedAsync(int shiftId);
    Task<IReadOnlyDictionary<int, int>> GetOccupiedCountsAsync(IReadOnlyCollection<int> shiftIds);

    //shift  signup
    Task AddSignupAsync(ShiftSignup signup);
    // Overlap with another Approved or Attended sign-up of the same volunteer.
    Task<bool> HasApprovedOverlapAsync(int userId, int excludeShiftId, DateTime startTime,
        DateTime endTime);
    Task<IReadOnlyList<ShiftSignup>> GetPendingByEventIdAsync(int eventId);

    Task<IReadOnlyList<ShiftSignup>> GetRosterByShiftIdAsync(int shiftId);

    Task<IReadOnlyList<ShiftSignup>> GetByUserIdAsync(
        int userId,
        DateTime? fromUtc,
        DateTime? toExclusiveUtc);

    Task<ShiftSignup?> GetSignupByIdAsync(int signupId);
}
