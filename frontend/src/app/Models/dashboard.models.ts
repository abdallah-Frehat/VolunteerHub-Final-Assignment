/** Dashboard DTOs from Dashboard/DashboardDtos.cs. */
export interface DashboardKpisDto {
  activeVolunteers: number;
  upcomingEvents: number;
  hoursThisMonth: number;
  attendanceRate: number;
}

export interface AttendanceCountsRow {
  attended: number;
  noShow: number;
  approved: number;
}

export interface MonthlyHoursPointDto {
  month: string;
  hours: number;
}

export interface MonthlyHoursRow {
  year: number;
  month: number;
  hours: number;
}

export interface EventAttendanceDto {
  eventId: number;
  title: string;
  totalSignups: number;
  attended: number;
  noShow: number;
}
