using VolunteerHub.Core.DTOs.Dashboard;

namespace VolunteerHub.Core.Repositry;

public interface IDashboardRepository
{
   
    Task<int> CountActiveVolunteersAsync(DateTime since, int? coordinatorId);
    Task<int> CountUpcomingEventsAsync(DateTime from, DateTime to, int? coordinatorId);
    Task<decimal> SumHoursCreditedAsync(DateTime from, DateTime to, int? coordinatorId);
    Task<AttendanceCountsRow> GetAttendanceCountsAsync(DateTime from, DateTime to, int? coordinatorId);

    Task<List<MonthlyHoursRow>> GetHoursPerMonthAsync(DateTime from, DateTime to, int? coordinatorId);
    Task<List<EventAttendanceDto>> GetAttendancePerEventAsync(int take, int? coordinatorId);

}