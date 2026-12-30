import { Injectable, computed, signal } from '@angular/core';
import { LoginResponse, Role } from '../models/api.models';

interface SessionUser { token: string; expiresAt: number; userId: number; role: Role }
const storageKey = 'volunteerhub.session';

@Injectable({ providedIn: 'root' })
export class Session {
  readonly user = signal<SessionUser | null>(null);
  readonly role = computed(() => this.user()?.role ?? null);
  readonly staff = computed(() => this.role() === 'Coordinator' || this.role() === 'Admin');
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    try {
      const value = sessionStorage.getItem(storageKey);
      if (value) this.accept(JSON.parse(value) as LoginResponse);
    } catch { this.clear(); }
  }

  accept(response: LoginResponse) {
    const payload = response.token.split('.')[1];
    if (!payload) throw new Error('Invalid token response.');
    const normalized = payload.replace(/-/g, '+').replace(/_/g, '/');
    const data = JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(normalized.padEnd(Math.ceil(normalized.length / 4) * 4, '=')), c => c.charCodeAt(0)))) as Record<string, unknown>;
    const role = String(data['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ?? data['role'] ?? '');
    const id = Number(data['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier'] ?? data['nameid'] ?? data['sub']);
    const exp = Math.min(Date.parse(response.expiresAt), Number(data['exp']) * 1000);
    if (!['Volunteer', 'Coordinator', 'Admin'].includes(role) || !Number.isInteger(id) || id < 1 || !Number.isFinite(exp) || exp <= Date.now()) throw new Error('Invalid or expired session.');
    clearTimeout(this.timer);
    this.user.set({ token: response.token, expiresAt: exp, userId: id, role: role as Role });
    try { sessionStorage.setItem(storageKey, JSON.stringify(response)); } catch { /* in-memory session remains available */ }
    this.scheduleExpiry();
  }

  accessToken() {
    const value = this.user();
    if (!value || value.expiresAt <= Date.now()) { this.clear(); return null; }
    return value.token;
  }

  clear() {
    clearTimeout(this.timer);
    this.user.set(null);
    try { sessionStorage.removeItem(storageKey); } catch { /* storage may be disabled */ }
  }

  private scheduleExpiry() {
    const value = this.user();
    if (!value) return;
    const remaining = value.expiresAt - Date.now();
    if (remaining <= 0) { this.clear(); return; }
    this.timer = setTimeout(() => this.scheduleExpiry(), Math.min(remaining, 2_147_000_000));
  }
}
