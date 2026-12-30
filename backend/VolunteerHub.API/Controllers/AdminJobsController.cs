using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.API.Controllers;

[ApiController]
[Route("api/admin/jobs")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class AdminJobsController(IRecurringJobManager recurringJobs) : ControllerBase
{

    [HttpPost("mark-noshows")]
    public IActionResult TriggerMarkNoShows()
    {
        recurringJobs.Trigger(RecurringJobIds.MarkNoShows);
        return Accepted(new
        {
            jobId = RecurringJobIds.MarkNoShows,
            message = "No-show job triggered. Check /hangfire for the result."
        });
    }

    [HttpPost("complete-events")]
    public IActionResult TriggerCompleteEvents()
    {
        recurringJobs.Trigger(RecurringJobIds.CompleteEvents);
        return Accepted(new
        {
            jobId = RecurringJobIds.CompleteEvents,
            message = "Complete-events job triggered. Check /hangfire for the result."
        });
    }
}