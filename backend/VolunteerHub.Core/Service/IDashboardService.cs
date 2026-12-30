using VolunteerHub.Core.DTOs.Dashboard;

namespace VolunteerHub.Core.Service;

public interface IDashboardService
{
    Task<DashboardKpisDto> GetKpisAsync();
    Task<List<MonthlyHoursPointDto>> GetHoursPerMonthAsync();
    Task<List<EventAttendanceDto>> GetAttendancePerEventAsync();
}