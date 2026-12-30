using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository;

public class ShiftRepository(AppDbContext db) : IShiftRepository
{
    public async Task<Shift?> GetByIdAsync(int id) =>
        await db.Shifts.FirstOrDefaultAsync(shift => shift.Id == id);

    public async Task AddAsync(Shift shift)
    {
        await db.Shifts.AddAsync(shift);
        await db.SaveChangesAsync();
    }

    public async Task SaveChangesAsync() =>
        await db.SaveChangesAsync();

    public async Task<int> CountApprovedAsync(int shiftId) =>
        await db.ShiftSignups.CountAsync(signup =>
            signup.ShiftId == shiftId &&
            signup.Status == ShiftSignupStatuses.Approved);

    public async Task<IReadOnlyDictionary<int, int>> GetApprovedCountsAsync(
        IReadOnlyCollection<int> shiftIds)
    {
        if (shiftIds.Count == 0)
        {
            return new Dictionary<int, int>();
        }

        var rows = await db.ShiftSignups
            .Where(signup =>
                shiftIds.Contains(signup.ShiftId) &&
                signup.Status == ShiftSignupStatuses.Approved)
            .GroupBy(signup => signup.ShiftId)
            .Select(group => new { ShiftId = group.Key, Count = group.Count() })
            .ToListAsync();

        return rows.ToDictionary(row => row.ShiftId, row => row.Count);
    }

    public async Task<int> CountOccupiedAsync(int shiftId) =>
        await db.ShiftSignups.CountAsync(signup =>
            signup.ShiftId == shiftId &&
            (signup.Status == ShiftSignupStatuses.Approved ||
             signup.Status == ShiftSignupStatuses.Attended));

    public async Task<IReadOnlyDictionary<int, int>> GetOccupiedCountsAsync(
        IReadOnlyCollection<int> shiftIds)
    {
        if (shiftIds.Count == 0)
        {
            return new Dictionary<int, int>();
        }

        var rows = await db.ShiftSignups
            .Where(signup =>
                shiftIds.Contains(signup.ShiftId) &&
                (signup.Status == ShiftSignupStatuses.Approved ||
                 signup.Status == ShiftSignupStatuses.Attended))
            .GroupBy(signup => signup.ShiftId)
            .Select(group => new { ShiftId = group.Key, Count = group.Count() })
            .ToListAsync();

        return rows.ToDictionary(row => row.ShiftId, row => row.Count);
    }

//shift signup
    public async Task AddSignupAsync(ShiftSignup signup)
    {
        await db.ShiftSignups.AddAsync(signup);
        await db.SaveChangesAsync();
    }
    public async Task<bool> HasApprovedOverlapAsync(
    int userId,
    int excludeShiftId,
    DateTime startTime,
    DateTime endTime) =>
    await db.ShiftSignups.AnyAsync(signup =>
        signup.UserId == userId &&
        signup.ShiftId != excludeShiftId &&
        (signup.Status == ShiftSignupStatuses.Approved ||
         signup.Status == ShiftSignupStatuses.Attended) &&
        signup.Shift != null &&
        signup.Shift.StartTime < endTime &&
        signup.Shift.EndTime > startTime);

    public async Task<IReadOnlyList<ShiftSignup>> GetPendingByEventIdAsync(int eventId) =>
    await db.ShiftSignups
        .AsNoTracking()
        .Where(signup =>
            signup.Status == ShiftSignupStatuses.Pending &&
            signup.Shift != null &&
            signup.Shift.EventId == eventId)
        .OrderBy(signup => signup.SignedUpAt)
        .ToListAsync();

    public async Task<IReadOnlyList<ShiftSignup>> GetRosterByShiftIdAsync(int shiftId) =>
        await db.ShiftSignups
            .AsNoTracking()
            .Include(signup => signup.Shift)
            .Include(signup => signup.User)
            .Where(signup => signup.ShiftId == shiftId)
            .OrderBy(signup => signup.SignedUpAt)
            .ThenBy(signup => signup.Id)
            .ToListAsync();

    public async Task<IReadOnlyList<ShiftSignup>> GetByUserIdAsync(
        int userId,
        DateTime? fromUtc,
        DateTime? toExclusiveUtc)
    {
        // All statuses are returned: My Shifts must show Pending, Approved,
        // Rejected, Cancelled, Attended and NoShow records belonging to the caller.
        // Date filtering is against Shift.StartTime (UTC), inclusive of the whole
        // 'to' calendar day via the exclusive upper bound.
        return await db.ShiftSignups
            .AsNoTracking()
            .Include(signup => signup.Shift)
                .ThenInclude(shift => shift!.Event)
            .Where(signup =>
                signup.UserId == userId &&
                signup.Shift != null &&
                signup.Shift.Event != null &&
                (!fromUtc.HasValue || signup.Shift.StartTime >= fromUtc.Value) &&
                (!toExclusiveUtc.HasValue || signup.Shift.StartTime < toExclusiveUtc.Value))
            .OrderBy(signup => signup.Shift!.StartTime)
            .ThenBy(signup => signup.Id)
            .ToListAsync();
    }

    public async Task<ShiftSignup?> GetSignupByIdAsync(int signupId) =>
    await db.ShiftSignups
        .Include(signup => signup.Shift)
        .FirstOrDefaultAsync(signup => signup.Id == signupId);
}
