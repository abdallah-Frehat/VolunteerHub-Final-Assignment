using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Constants;
using VolunteerHub.Core.DTOs.Dashboard;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository;

public class DashboardRepository(AppDbContext db) : IDashboardRepository
{
    public Task<int> CountActiveVolunteersAsync(DateTime since, int? coordinatorId)
    {
        var query = db.ShiftSignups
            .AsNoTracking()
            .Where(s => s.Status == SignupStatuses.Attended
                     && s.CheckInTime >= since);

        if (coordinatorId.HasValue)
            query = query.Where(s => s.Shift!.Event!.CoordinatorId == coordinatorId.Value);

        return query
            .Select(s => s.UserId)
            .Distinct()
            .CountAsync();
    }
    public Task<int> CountUpcomingEventsAsync(DateTime from, DateTime to, int? coordinatorId)
    {
        var query = db.Events
            .AsNoTracking()
            .Where(e => e.Status == EventStatuses.Published
                     && e.StartDate >= from
                     && e.StartDate <= to);

        if (coordinatorId.HasValue)
            query = query.Where(e => e.CoordinatorId == coordinatorId.Value);

        return query.CountAsync();
    }
    public Task<decimal> SumHoursCreditedAsync(DateTime from, DateTime to, int? coordinatorId)
    {
        var query = db.ShiftSignups
            .AsNoTracking()
            .Where(s => s.Status == SignupStatuses.Attended
                     && s.CheckInTime >= from
                     && s.CheckInTime < to);

        if (coordinatorId.HasValue)
            query = query.Where(s => s.Shift!.Event!.CoordinatorId == coordinatorId.Value);

        
        return query.SumAsync(s => s.HoursCredited);
    }
    public async Task<AttendanceCountsRow> GetAttendanceCountsAsync(DateTime from, DateTime to, int? coordinatorId)
    {
        string[] countedStatuses =
            [SignupStatuses.Attended, SignupStatuses.NoShow, SignupStatuses.Approved];

        var query = db.ShiftSignups
            .AsNoTracking()
            .Where(s => s.Shift!.EndTime >= from
                     && s.Shift.EndTime <= to
                     && countedStatuses.Contains(s.Status));

        if (coordinatorId.HasValue)
            query = query.Where(s => s.Shift!.Event!.CoordinatorId == coordinatorId.Value);

        
        var counts = await query
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        int CountOf(string status) => counts.FirstOrDefault(c => c.Status == status)?.Count ?? 0;

        return new AttendanceCountsRow(
            CountOf(SignupStatuses.Attended),
            CountOf(SignupStatuses.NoShow),
            CountOf(SignupStatuses.Approved));
    }

    public async Task<List<MonthlyHoursRow>> GetHoursPerMonthAsync(DateTime from, DateTime to, int? coordinatorId)
    {
        var query = db.ShiftSignups
            .AsNoTracking()
            .Where(s => s.Status == SignupStatuses.Attended
                     && s.CheckInTime >= from
                     && s.CheckInTime < to);

        if (coordinatorId.HasValue)
            query = query.Where(s => s.Shift!.Event!.CoordinatorId == coordinatorId.Value);

        return await query
            .GroupBy(s => new { Year = s.CheckInTime!.Value.Year, Month = s.CheckInTime.Value.Month })
            .Select(g => new MonthlyHoursRow(g.Key.Year, g.Key.Month, g.Sum(x => x.HoursCredited)))
            .ToListAsync();
    }
    public async Task<List<EventAttendanceDto>> GetAttendancePerEventAsync(int take, int? coordinatorId)
    {
        var query = db.ShiftSignups.AsNoTracking().AsQueryable();

        if (coordinatorId.HasValue)
            query = query.Where(s => s.Shift!.Event!.CoordinatorId == coordinatorId.Value);

        return await query
            .GroupBy(s => new { s.Shift!.EventId, s.Shift.Event!.Title })
            .OrderByDescending(g => g.Count())      

            .ThenBy(g => g.Key.EventId)
            .Take(take)
            .Select(g => new EventAttendanceDto(
                g.Key.EventId,
                g.Key.Title,
                g.Count(),
                g.Count(x => x.Status == SignupStatuses.Attended),
                g.Count(x => x.Status == SignupStatuses.NoShow)))
            .ToListAsync();
    }
}