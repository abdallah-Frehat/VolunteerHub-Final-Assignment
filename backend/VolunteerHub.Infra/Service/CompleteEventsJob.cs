using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service;

public sealed class CompleteEventsJob(
    AppDbContext db,
    ILogger<CompleteEventsJob> logger)
{
    private const string PublishedStatus = "Published";
    private const string CompletedStatus = "Completed";

    public async Task RunAsync()
    {
        var now = DateTime.UtcNow;
        var updated = await db.Events
            .Where(e => e.Status == PublishedStatus && e.EndDate < now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(e => e.Status, CompletedStatus));

        logger.LogInformation(
            "Complete-events job finished: {Count} event(s) marked Completed.", updated);
    }
}