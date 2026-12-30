using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service;

public sealed class NoShowJob(
    AppDbContext db,
    IShiftNoShowService noShowService,
    ILogger<NoShowJob> logger)
{
    public async Task RunAsync()
    {
        var now = DateTime.UtcNow;

        // Approved signups whose shift ended without a check-in.
        var signupIds = await db.ShiftSignups
            .AsNoTracking()
            .Where(ss => ss.Status == ShiftSignupStatuses.Approved &&
                         ss.CheckInTime == null &&
                         ss.Shift != null &&
                         ss.Shift.EndTime < now)
            .Select(ss => ss.Id)
            .ToListAsync();

        var marked = 0;

        foreach (var signupId in signupIds)
        {
            try
            {
                await noShowService.TransitionSignupToNoShowAsync(signupId, now);
                marked++;
            }
            catch (Exception ex)
            {
                // One bad row must not stop the rest of the batch.
                logger.LogError(ex, "Failed to mark signup {SignupId} as NoShow.", signupId);
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }

        logger.LogInformation(
            "No-show job finished: {Marked} of {Total} signups marked NoShow.",
            marked, signupIds.Count);
    }
}