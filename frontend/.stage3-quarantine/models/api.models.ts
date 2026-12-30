export type Role = 'Volunteer' | 'Coordinator' | 'Admin';

export interface LoginResponse { token: string; expiresAt: string }
export interface RegisterResponse extends LoginResponse { fullName: string; email: string; role: Role }
export interface PageResponse<T> { items: T[]; page: number; pageSize: number; total?: number; totalCount?: number; totalPages?: number }
export interface Page<T> { items: T[]; page: number; pageSize: number; total: number; totalPages: number }

export function normalizePage<T>(value: PageResponse<T>): Page<T> {
  const total = value.total ?? value.totalCount ?? 0;
  return { items: value.items ?? [], page: value.page, pageSize: value.pageSize, total,
    totalPages: value.totalPages ?? Math.ceil(total / Math.max(1, value.pageSize)) };
}

export interface Skill { id: number; name: string }
export interface Shift { id: number; eventId: number; title: string; startTime: string; endTime: string; capacity: number; approvedSignups: number; placesLeft: number }
export interface EventItem { id: number; title: string; description: string; location: string; city: string; startDate: string; endDate: string; coverImageUrl: string | null; status: string; createdAt: string; coordinatorId: number; requiredSkills: Skill[]; shifts: Shift[] }
export interface EventWrite { title: string; description: string; location: string; city: string; startDate: string; endDate: string; coverImageUrl: string | null; requiredSkillIds: number[] }
export interface ShiftWrite { title: string | null; startTime: string; endTime: string; capacity: number }
export interface Signup { id: number; shiftId: number; userId: number; status: string; signedUpAt: string; decisionReason: string | null }
export interface CheckInResult { shiftId: number; signupId: number; checkInTime: string; hoursCredited: number; message: string }
export interface Profile { id: number; city: string | null; dateOfBirth: string | null; bio: string | null; totalHours: number; photoUrl: string | null; skills: Skill[] }
export interface HistoryItem { shiftSignupId: number; shiftId: number; shiftTitle: string; eventId: number; eventTitle: string; shiftStartTime: string; shiftEndTime: string; checkInTime: string | null; hoursCredited: number; status: string }
export interface HoursHistory { totalCreditedHours: number; attendedShiftsCount: number; attendedShifts: HistoryItem[] }
export interface NotificationItem { id: number; title: string; message: string; link: string | null; isRead: boolean; createdAt: string }
export interface DashboardKpis { activeVolunteers: number; upcomingEvents: number; hoursThisMonth: number; attendanceRate: number }
export interface MonthHours { month: string; hours: number }
export interface EventAttendance { eventId: number; title: string; totalSignups: number; attended: number; noShow: number }
export interface ReportRow { volunteerId: number; fullName: string; email: string; shiftsAttended: number; totalHours: number }
export interface AdminUser { id: number; fullName: string; email: string; phoneNumber: string | null; roleName: Role; isActive: boolean; createdAt: string }
export interface VolunteerItem { userId: number; fullName: string; email: string; phoneNumber: string | null; city: string | null; totalHours: number; isActive: boolean }
export interface VolunteerDetail extends VolunteerItem { photoUrl: string | null; createdAt: string; dateOfBirth: string | null; bio: string | null; skills: Skill[] }
