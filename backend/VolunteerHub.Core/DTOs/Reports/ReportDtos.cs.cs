namespace VolunteerHub.Core.DTOs.Reports;


public record VolunteerHoursReportRowDto(
    int VolunteerId,
    string FullName,
    string Email,
    int ShiftsAttended,
    decimal TotalHours);