namespace VolunteerHub.Core.DTOs.Dashboard;


public record DashboardKpisDto(int ActiveVolunteers, int UpcomingEvents, decimal HoursThisMonth, decimal AttendanceRate);
public record AttendanceCountsRow(int Attended, int NoShow, int Approved);

public record MonthlyHoursPointDto(string Month, decimal Hours);

public record MonthlyHoursRow(int Year, int Month, decimal Hours);
public record EventAttendanceDto(int EventId, string Title, int TotalSignups, int Attended, int NoShow);
