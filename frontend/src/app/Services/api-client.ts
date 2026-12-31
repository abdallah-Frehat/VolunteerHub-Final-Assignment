import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../Environments/environment';
import {
  AdminUserListItemDto,
  AssignUserRoleRequestDto,
  AssignUserRoleResponseDto,
  AttendedShiftHistoryItemDto,
  CreateEventRequestDto,
  CreateShiftRequestDto,
  CreateSkillRequestDto,
  DashboardKpisDto,
  EventAttendanceDto,
  EventCoverImageResponseDto,
  EventResponseDto,
  EventWithPendingSignupsDto,
  LoginRequestDto,
  LoginResponseDto,
  ManualCheckInRequest,
  MessageResponseDto,
  MarkAllReadResponseDto,
  MonthlyHoursPointDto,
  MyShiftItemDto,
  MyShiftsQuery,
  NotificationResponseDto,
  PageResult,
  PagedResultDto,
  ProfilePhotoResponseDto,
  RejectSignupRequestDto,
  RegisterRequestDto,
  RegisterResponseDto,
  ResetPasswordRequestDto,
  SelectVolunteerSkillsRequestDto,
  ShiftCheckInRequest,
  ShiftCheckInResponse,
  ShiftResponseDto,
  ShiftRosterEntryDto,
  ShiftSignupResponseDto,
  SignupRequestDto,
  SignupRequestsQuery,
  SkillResponseDto,
  UnreadCountResponseDto,
  UpdateEventRequestDto,
  UpdateShiftRequestDto,
  UpdateSkillRequestDto,
  UpdateUserActiveStatusRequestDto,
  UpdateVolunteerProfileDto,
  VolunteerDetailDto,
  VolunteerHoursHistoryResponseDto,
  VolunteerHoursReportRowDto,
  VolunteerListItemDto,
  VolunteerProfileResponseDto,
} from '../Models';
import { QueryRecord } from '../Models/common.models';
import { EventQuery } from '../Models/event.models';

/**
 * F27 / F33: the single injectable API client.
 * Every URL matches an inspected VolunteerHub.API controller route; no component
 * builds a host or endpoint string. All calls use the same-origin credential mode.
 */
@Injectable({ providedIn: 'root' })
export class ApiClient {
  private readonly http = inject(HttpClient);
  private readonly base = environment.apiBaseUrl;
  private readonly credentials = environment.credentialsMode;

  private buildParams(query: QueryRecord = {}): HttpParams {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value === null || value === undefined || value === '') continue;
      params = params.set(key, String(value));
    }
    return params;
  }

  private get<T>(path: string, query: QueryRecord = {}): Observable<T> {
    return this.http.get<T>(`${this.base}${path}`, {
      params: this.buildParams(query),
      credentials: this.credentials,
    });
  }

  private post<T>(path: string, body: unknown = null): Observable<T> {
    return this.http.post<T>(`${this.base}${path}`, body, { credentials: this.credentials });
  }

  private put<T>(path: string, body: unknown): Observable<T> {
    return this.http.put<T>(`${this.base}${path}`, body, { credentials: this.credentials });
  }

  private patch<T>(path: string, body: unknown = null): Observable<T> {
    return this.http.patch<T>(`${this.base}${path}`, body, { credentials: this.credentials });
  }

  private delete<T = void>(path: string): Observable<T> {
    return this.http.delete<T>(`${this.base}${path}`, { credentials: this.credentials });
  }

  // AuthController — /api/Auth/*
  login(body: LoginRequestDto): Observable<LoginResponseDto> {
    return this.post<LoginResponseDto>('/auth/login', body);
  }

  register(body: RegisterRequestDto): Observable<RegisterResponseDto> {
    return this.post<RegisterResponseDto>('/auth/register', body);
  }

  verifyEmail(email: string, code: string): Observable<void> {
    return this.post<void>('/auth/verify-email', { email, code });
  }

  resendVerification(email: string): Observable<{ emailSent: boolean }> {
    return this.post<{ emailSent: boolean }>('/auth/resend-verification', { email });
  }

  forgotPassword(email: string): Observable<MessageResponseDto> {
    return this.post<MessageResponseDto>('/auth/forgot-password', { email });
  }

  resetPassword(body: ResetPasswordRequestDto): Observable<MessageResponseDto> {
    return this.post<MessageResponseDto>('/auth/reset-password', body);
  }

  logout(): Observable<void> {
    return this.post<void>('/auth/logout');
  }

  // EventsController — /api/Events*
  getEvents(query: EventQuery = {}): Observable<PageResult<EventResponseDto>> {
    return this.get<PageResult<EventResponseDto>>('/events', query as QueryRecord);
  }

  getEvent(id: number): Observable<EventResponseDto> {
    return this.get<EventResponseDto>(`/events/${id}`);
  }

  createEvent(body: CreateEventRequestDto): Observable<EventResponseDto> {
    return this.post<EventResponseDto>('/events', body);
  }

  updateEvent(id: number, body: UpdateEventRequestDto): Observable<EventResponseDto> {
    return this.put<EventResponseDto>(`/events/${id}`, body);
  }

  publishEvent(id: number): Observable<EventResponseDto> {
    return this.post<EventResponseDto>(`/events/${id}/publish`);
  }

  cancelEvent(id: number): Observable<EventResponseDto> {
    return this.post<EventResponseDto>(`/events/${id}/cancel`);
  }

  deleteEvent(id: number): Observable<void> {
    return this.delete<void>(`/events/${id}`);
  }

  // EventCoverImagesController — stores a picture; the event keeps its URL
  uploadEventCover(file: File): Observable<EventCoverImageResponseDto> {
    const data = new FormData();
    data.append('file', file);
    return this.post<EventCoverImageResponseDto>('/events/cover-image', data);
  }

  // ShiftsController — /api/events/* and /api/shifts/* and /api/signups/*
  createShift(eventId: number, body: CreateShiftRequestDto): Observable<ShiftResponseDto> {
    return this.post<ShiftResponseDto>(`/events/${eventId}/shifts`, body);
  }

  updateShift(shiftId: number, body: UpdateShiftRequestDto): Observable<ShiftResponseDto> {
    return this.put<ShiftResponseDto>(`/shifts/${shiftId}`, body);
  }

  signUpForShift(shiftId: number): Observable<ShiftSignupResponseDto> {
    return this.post<ShiftSignupResponseDto>(`/shifts/${shiftId}/signup`);
  }

  // SignupRequestsController — EventStaff; a Coordinator gets only their own events
  getEventsWithPendingSignups(): Observable<EventWithPendingSignupsDto[]> {
    return this.get<EventWithPendingSignupsDto[]>('/signups/pending-events');
  }

  getSignupRequests(query: SignupRequestsQuery): Observable<PageResult<SignupRequestDto>> {
    return this.get<PageResult<SignupRequestDto>>('/signups', query as QueryRecord);
  }

  getShiftRoster(shiftId: number): Observable<ShiftRosterEntryDto[]> {
    return this.get<ShiftRosterEntryDto[]>(`/shifts/${shiftId}/roster`);
  }

  approveSignup(signupId: number): Observable<ShiftSignupResponseDto> {
    return this.post<ShiftSignupResponseDto>(`/signups/${signupId}/approve`);
  }

  rejectSignup(
    signupId: number,
    body?: RejectSignupRequestDto,
  ): Observable<ShiftSignupResponseDto> {
    return this.post<ShiftSignupResponseDto>(`/signups/${signupId}/reject`, body ?? null);
  }

  cancelSignup(signupId: number): Observable<ShiftSignupResponseDto> {
    return this.post<ShiftSignupResponseDto>(`/signups/${signupId}/cancel`);
  }

  // MyShiftsController — VolunteerOnly; the user comes from the token
  getMyShifts(query: MyShiftsQuery = {}): Observable<MyShiftItemDto[]> {
    return this.get<MyShiftItemDto[]>('/me/shifts', { from: query.from, to: query.to });
  }

  // ShiftQrController — /api/shiftqr/*
  getShiftQr(shiftId: number): Observable<Blob> {
    return this.http.get(`${this.base}/shiftqr/${shiftId}/qr`, {
      responseType: 'blob',
      // F53: the code expires, so a stored copy is never useful.
      cache: 'no-store',
      credentials: this.credentials,
    });
  }

  checkIn(shiftId: number, body: ShiftCheckInRequest): Observable<ShiftCheckInResponse> {
    return this.post<ShiftCheckInResponse>(`/shiftqr/${shiftId}/check-in`, body);
  }

  manualCheckIn(shiftId: number, body: ManualCheckInRequest): Observable<ShiftCheckInResponse> {
    return this.post<ShiftCheckInResponse>(`/shiftqr/${shiftId}/manual-check-in`, body);
  }

  // VolunteerProfileController / FileUpoldeController
  getMyProfile(): Observable<VolunteerProfileResponseDto> {
    return this.get<VolunteerProfileResponseDto>('/volunteers/me/profile');
  }

  updateMyProfile(body: UpdateVolunteerProfileDto): Observable<VolunteerProfileResponseDto> {
    return this.put<VolunteerProfileResponseDto>('/volunteers/me/profile', body);
  }

  selectMySkills(body: SelectVolunteerSkillsRequestDto): Observable<VolunteerProfileResponseDto> {
    return this.put<VolunteerProfileResponseDto>('/volunteers/me/profile/skills', body);
  }

  uploadProfilePhoto(file: File): Observable<ProfilePhotoResponseDto> {
    const data = new FormData();
    data.append('file', file);
    return this.post<ProfilePhotoResponseDto>('/FileUpolde/upload-image', data);
  }

  getMyHoursHistory(): Observable<VolunteerHoursHistoryResponseDto> {
    return this.get<VolunteerHoursHistoryResponseDto>('/volunteers/me/history');
  }

  // VolunteersController — EventStaff
  getVolunteers(query: QueryRecord = {}): Observable<PageResult<VolunteerListItemDto>> {
    return this.get<PageResult<VolunteerListItemDto>>('/volunteers', query);
  }

  getVolunteer(userId: number): Observable<VolunteerDetailDto> {
    return this.get<VolunteerDetailDto>(`/volunteers/${userId}`);
  }

  // SkillsController
  getSkills(): Observable<SkillResponseDto[]> {
    return this.get<SkillResponseDto[]>('/skills');
  }

  getSkill(id: number): Observable<SkillResponseDto> {
    return this.get<SkillResponseDto>(`/skills/${id}`);
  }

  createSkill(body: CreateSkillRequestDto): Observable<SkillResponseDto> {
    return this.post<SkillResponseDto>('/skills', body);
  }

  updateSkill(id: number, body: UpdateSkillRequestDto): Observable<SkillResponseDto> {
    return this.put<SkillResponseDto>(`/skills/${id}`, body);
  }

  deleteSkill(id: number): Observable<void> {
    return this.delete<void>(`/skills/${id}`);
  }

  // NotificationsController
  getNotifications(page = 1, pageSize = 20): Observable<PageResult<NotificationResponseDto>> {
    return this.get<PageResult<NotificationResponseDto>>('/notifications', { page, pageSize });
  }

  getUnreadCount(): Observable<UnreadCountResponseDto> {
    return this.get<UnreadCountResponseDto>('/notifications/unread-count');
  }

  markNotificationRead(id: number): Observable<void> {
    return this.patch<void>(`/notifications/${id}/read`);
  }

  markAllNotificationsRead(): Observable<MarkAllReadResponseDto> {
    return this.patch<MarkAllReadResponseDto>('/notifications/read-all');
  }

  // DashboardController — EventStaff
  getDashboardKpis(): Observable<DashboardKpisDto> {
    return this.get<DashboardKpisDto>('/dashboard/kpis');
  }

  getHoursPerMonth(): Observable<MonthlyHoursPointDto[]> {
    return this.get<MonthlyHoursPointDto[]>('/dashboard/charts/hours-per-month');
  }

  getAttendancePerEvent(): Observable<EventAttendanceDto[]> {
    return this.get<EventAttendanceDto[]>('/dashboard/charts/attendance-per-event');
  }

  // ReportsController — JSON rows for browser-generated Excel/PDF export
  getVolunteerHoursReport(from?: string, to?: string): Observable<VolunteerHoursReportRowDto[]> {
    return this.get<VolunteerHoursReportRowDto[]>('/reports/volunteer-hours', { from, to });
  }

  // AdminUsersController
  getAdminUsers(query: QueryRecord = {}): Observable<PagedResultDto<AdminUserListItemDto>> {
    return this.get<PagedResultDto<AdminUserListItemDto>>('/admin/users', query);
  }

  assignUserRole(
    userId: number,
    body: AssignUserRoleRequestDto,
  ): Observable<AssignUserRoleResponseDto> {
    return this.put<AssignUserRoleResponseDto>(`/admin/users/${userId}/role`, body);
  }

  setUserActiveStatus(userId: number, body: UpdateUserActiveStatusRequestDto): Observable<void> {
    return this.patch<void>(`/admin/users/${userId}/active-status`, body);
  }
}
