using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Constants;
using VolunteerHub.Core.DTOs.Reports;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository;

public class ReportRepository(AppDbContext db) : IReportRepository
{
    public async Task<List<VolunteerHoursReportRowDto>> GetVolunteerHoursAsync(
        DateTime from, DateTime toExclusive, int? coordinatorId)
    {
        var query = db.ShiftSignups
            .AsNoTracking()
            .Where(s => s.Status == SignupStatuses.Attended
                     && s.CheckInTime >= from
                     && s.CheckInTime < toExclusive);

        if (coordinatorId.HasValue)
            query = query.Where(s => s.Shift!.Event!.CoordinatorId == coordinatorId.Value);

        return await query
            .GroupBy(s => new { s.UserId, s.User!.FullName, s.User.Email })
            .OrderByDescending(g => g.Sum(x => x.HoursCredited))
            .ThenBy(g => g.Key.FullName)
            .Select(g => new VolunteerHoursReportRowDto(
                g.Key.UserId,
                g.Key.FullName,
                g.Key.Email,
                g.Count(),
                g.Sum(x => x.HoursCredited)))
            .ToListAsync();
    }
}