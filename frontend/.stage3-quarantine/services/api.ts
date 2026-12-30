import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { map } from 'rxjs';
import { environment } from '../../environments/environment';
import { AdminUser, CheckInResult, DashboardKpis, EventAttendance, EventItem, EventWrite, HoursHistory, LoginResponse, MonthHours, NotificationItem, PageResponse, Profile, RegisterResponse, ReportRow, Shift, ShiftWrite, Signup, Skill, VolunteerDetail, VolunteerItem, normalizePage } from '../models/api.models';

export type Query = Record<string, string | number | boolean | null | undefined>;

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  private readonly base = environment.apiBaseUrl;
  private params(query: Query = {}) {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) if (value !== '' && value !== null && value !== undefined) params = params.set(key, String(value));
    return params;
  }
  private get<T>(path: string, query: Query = {}) { return this.http.get<T>(`${this.base}${path}`, { params: this.params(query) }); }
  private post<T>(path: string, body: unknown = null) { return this.http.post<T>(`${this.base}${path}`, body); }
  private put<T>(path: string, body: unknown) { return this.http.put<T>(`${this.base}${path}`, body); }
  private patch<T>(path: string, body: unknown = null) { return this.http.patch<T>(`${this.base}${path}`, body); }
  private delete(path: string) { return this.http.delete<void>(`${this.base}${path}`); }

  login(email: string, password: string) { return this.post<LoginResponse>('/auth/login', { email, password }); }
  register(body: { email: string; password: string; fullName: string; phoneNumber: string }) { return this.post<RegisterResponse>('/auth/register', body); }
  logout() { return this.post<void>('/auth/logout'); }
  events(query: Query = {}) { return this.get<PageResponse<EventItem>>('/events', query).pipe(map(normalizePage<EventItem>)); }
  event(id: number) { return this.get<EventItem>(`/events/${id}`); }
  saveEvent(body: EventWrite, id?: number) { return id ? this.put<EventItem>(`/events/${id}`, body) : this.post<EventItem>('/events', body); }
  publishEvent(id: number) { return this.post<EventItem>(`/events/${id}/publish`); }
  cancelEvent(id: number) { return this.post<EventItem>(`/events/${id}/cancel`); }
  deleteEvent(id: number) { return this.delete(`/events/${id}`); }
  saveShift(eventId: number, body: ShiftWrite, id?: number) { return id ? this.put<Shift>(`/shifts/${id}`, body) : this.post<Shift>(`/events/${eventId}/shifts`, body); }
  signup(id: number) { return this.post<Signup>(`/shifts/${id}/signup`); }
  cancelSignup(id: number) { return this.post<Signup>(`/signups/${id}/cancel`); }
  pending(eventId: number) { return this.get<Signup[]>(`/events/${eventId}/signups/pending`); }
  approve(id: number) { return this.post<Signup>(`/signups/${id}/approve`); }
  reject(id: number, reason: string) { return this.post<Signup>(`/signups/${id}/reject`, { reason: reason || null }); }
  qr(id: number) { return this.http.get(`${this.base}/shiftqr/${id}/qr`, { responseType: 'blob', params: { _: Date.now() } }); }
  checkIn(id: number, token: string) { return this.post<CheckInResult>(`/shiftqr/${id}/check-in`, { token }); }
  manualCheckIn(id: number, volunteerId: number) { return this.post<CheckInResult>(`/shiftqr/${id}/manual-check-in`, { volunteerId }); }
  profile() { return this.get<Profile>('/volunteers/me/profile'); }
  saveProfile(body: { city: string | null; dateOfBirth: string | null; bio: string | null }) { return this.put<Profile>('/volunteers/me/profile', body); }
  saveMySkills(skillIds: number[]) { return this.put<Profile>('/volunteers/me/profile/skills', { skillIds }); }
  uploadPhoto(file: File) { const data = new FormData(); data.append('file', file); return this.post<{ photoUrl: string }>('/FileUpolde/upload-image', data); }
  history() { return this.get<HoursHistory>('/volunteers/me/history'); }
  skills() { return this.get<Skill[]>('/skills'); }
  saveSkill(name: string, id?: number) { return id ? this.put<Skill>(`/skills/${id}`, { name }) : this.post<Skill>('/skills', { name }); }
  deleteSkill(id: number) { return this.delete(`/skills/${id}`); }
  notifications(page = 1) { return this.get<PageResponse<NotificationItem>>('/notifications', { page, pageSize: 10 }).pipe(map(normalizePage<NotificationItem>)); }
  unreadCount() { return this.get<{ count: number }>('/notifications/unread-count'); }
  readNotification(id: number) { return this.patch<void>(`/notifications/${id}/read`); }
  readAllNotifications() { return this.patch<{ updatedCount: number }>('/notifications/read-all'); }
  kpis() { return this.get<DashboardKpis>('/dashboard/kpis'); }
  months() { return this.get<MonthHours[]>('/dashboard/charts/hours-per-month'); }
  attendance() { return this.get<EventAttendance[]>('/dashboard/charts/attendance-per-event'); }
  report(from: string, to: string) { return this.get<ReportRow[]>('/reports/volunteer-hours', { from, to }); }
  users(query: Query) { return this.get<PageResponse<AdminUser>>('/admin/users', query).pipe(map(normalizePage<AdminUser>)); }
  setRole(id: number, roleName: string) { return this.put(`/admin/users/${id}/role`, { roleName }); }
  setActive(id: number, isActive: boolean) { return this.patch<void>(`/admin/users/${id}/active-status`, { isActive }); }
  job(name: 'mark-noshows' | 'complete-events') { return this.post<{ jobId: string; message: string }>(`/admin/jobs/${name}`); }
  volunteers(query: Query) { return this.get<PageResponse<VolunteerItem>>('/volunteers', query).pipe(map(normalizePage<VolunteerItem>)); }
  volunteer(id: number) { return this.get<VolunteerDetail>(`/volunteers/${id}`); }
}
