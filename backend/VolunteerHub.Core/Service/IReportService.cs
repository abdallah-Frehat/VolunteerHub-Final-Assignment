using VolunteerHub.Core.DTOs.Reports;

namespace VolunteerHub.Core.Service;

public interface IReportService
{
    Task<List<VolunteerHoursReportRowDto>> GetVolunteerHoursAsync(DateTime? from, DateTime? to);
}