using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs.Dashboard;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[Route("api/dashboard")]
[ApiController]
[Authorize(Policy = AuthorizationPolicies.EventStaff)]
public class DashboardController(IDashboardService dashboardService) : ControllerBase
{

    [HttpGet("kpis")]
    public async Task<ActionResult<DashboardKpisDto>> GetKpis()
        => Ok(await dashboardService.GetKpisAsync());

    
    [HttpGet("charts/hours-per-month")]
    public async Task<ActionResult<List<MonthlyHoursPointDto>>> GetHoursPerMonth()
        => Ok(await dashboardService.GetHoursPerMonthAsync());

    
    [HttpGet("charts/attendance-per-event")]
    public async Task<ActionResult<List<EventAttendanceDto>>> GetAttendancePerEvent()
        => Ok(await dashboardService.GetAttendancePerEventAsync());
}