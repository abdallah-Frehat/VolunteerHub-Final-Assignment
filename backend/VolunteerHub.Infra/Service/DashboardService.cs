using VolunteerHub.Core.DTOs.Dashboard;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

public class DashboardService(IDashboardRepository repository, ICurrentUser currentUser) : IDashboardService
{
    
    private int? ScopeCoordinatorId =>
        string.Equals(currentUser.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase)
            ? null
            : currentUser.UserId;

    public async Task<DashboardKpisDto> GetKpisAsync()
    {
        var scope = ScopeCoordinatorId;
        var now = DateTime.UtcNow;

        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var nextMonthStart = monthStart.AddMonths(1);

        var activeVolunteers = await repository.CountActiveVolunteersAsync(now.AddDays(-90), scope);
        var upcomingEvents = await repository.CountUpcomingEventsAsync(now, now.AddDays(30), scope);
        var hoursThisMonth = await repository.SumHoursCreditedAsync(monthStart, nextMonthStart, scope);

        
        var counts = await repository.GetAttendanceCountsAsync(now.AddDays(-30), now, scope);

        var approvedTotal = counts.Attended + counts.NoShow + counts.Approved;

        var attendanceRate = approvedTotal == 0
            ? 0m
            : Math.Round(counts.Attended * 100m / approvedTotal, 2);

        return new DashboardKpisDto(activeVolunteers, upcomingEvents, hoursThisMonth, attendanceRate);
    }

    public async Task<List<MonthlyHoursPointDto>> GetHoursPerMonthAsync()
    {
        var scope = ScopeCoordinatorId;
        var now = DateTime.UtcNow;

        var firstMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-5);
        var end = firstMonth.AddMonths(6);

        var rows = await repository.GetHoursPerMonthAsync(firstMonth, end, scope);

        return Enumerable.Range(0, 6)
            .Select(i =>
            {
                var month = firstMonth.AddMonths(i);
                var hours = rows.FirstOrDefault(r => r.Year == month.Year && r.Month == month.Month)?.Hours ?? 0;
                return new MonthlyHoursPointDto(month.ToString("yyyy-MM"), hours);
            })
            .ToList();
    }

    public Task<List<EventAttendanceDto>> GetAttendancePerEventAsync()
        => repository.GetAttendancePerEventAsync(10, ScopeCoordinatorId);
}