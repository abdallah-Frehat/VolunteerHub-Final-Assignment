using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs.Reports;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[Route("api/reports")]
[ApiController]
[Authorize(Policy = AuthorizationPolicies.EventStaff)]
public class ReportsController(IReportService reportService) : ControllerBase
{
    
    [HttpGet("volunteer-hours")]
    public async Task<ActionResult<List<VolunteerHoursReportRowDto>>> GetVolunteerHours(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
        => Ok(await reportService.GetVolunteerHoursAsync(from, to));
}