using VolunteerHub.Core.DTOs.Reports;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service;

public class ReportService(IReportRepository repository, ICurrentUser currentUser) : IReportService
{
    public async Task<List<VolunteerHoursReportRowDto>> GetVolunteerHoursAsync(DateTime? from, DateTime? to)
    {
        if (!from.HasValue || !to.HasValue)
            throw new BadRequestException("Both 'from' and 'to' dates are required.");

        var start = DateTime.SpecifyKind(from.Value.Date, DateTimeKind.Utc);
        var end = DateTime.SpecifyKind(to.Value.Date, DateTimeKind.Utc);

        if (end < start)
            throw new BadRequestException("'to' must not be before 'from'.");

        
        var toExclusive = end.AddDays(1);

       
        int? coordinatorId =
            string.Equals(currentUser.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase)
                ? null
                : currentUser.UserId;

        return await repository.GetVolunteerHoursAsync(start, toExclusive, coordinatorId);
    }
}