using VolunteerHub.Core.DTOs.Reports;

namespace VolunteerHub.Core.Repositry;

public interface IReportRepository
{
    Task<List<VolunteerHoursReportRowDto>> GetVolunteerHoursAsync(
        DateTime from, DateTime toExclusive, int? coordinatorId);
}