import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { LoginResponseDto, Role, isRole } from '../Models';

/** F28: the single trusted session source, derived from the backend login response. */
export interface SessionState {
  token: string;
  expiresAt: string;
  userId: number | null;
  role: Role | null;
  fullName: string;
  email: string;
}

export interface JwtClaims {
  role: Role | null;
  userId: number | null;
  email: string;
  fullName: string;
  exp: number | null;
}

const STORAGE_KEY = 'volunteerhub.session';
const ROLE_CLAIM = 'http://schemas.microsoft.com/ws/2008/06/identity/claims/role';
const ID_CLAIM = 'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier';
const NAME_CLAIM = 'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name';
const EMAIL_CLAIM = 'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress';

/** Reads role, user id and expiry from the JWT issued by JwtTokenService. */
export function decodeJwtClaims(token: string): JwtClaims | null {
  const parts = token.split('.');
  if (parts.length < 2 || !parts[1]) return null;
  try {
    const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
    const padded = base64.padEnd(Math.ceil(base64.length / 4) * 4, '=');
    const binary = atob(padded);
    const bytes = Uint8Array.from(binary, (char) => char.charCodeAt(0));
    const payload = JSON.parse(new TextDecoder().decode(bytes)) as Record<string, unknown>;
    const rawRole = payload[ROLE_CLAIM] ?? payload['role'];
    const rawId = payload[ID_CLAIM] ?? payload['nameid'] ?? payload['sub'];
    const id = Number(rawId);
    const exp = Number(payload['exp']);
    return {
      role: isRole(rawRole) ? rawRole : null,
      userId: Number.isInteger(id) && id > 0 ? id : null,
      email: typeof payload[EMAIL_CLAIM] === 'string' ? String(payload[EMAIL_CLAIM]) : '',
      fullName: typeof payload[NAME_CLAIM] === 'string' ? String(payload[NAME_CLAIM]) : '',
      exp: Number.isFinite(exp) && exp > 0 ? exp : null,
    };
  } catch {
    return null;
  }
}

@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly destroyRef = inject(DestroyRef);
  private readonly state = signal<SessionState | null>(null);
  private expiryTimer?: ReturnType<typeof setTimeout>;

  readonly session = this.state.asReadonly();
  readonly token = computed(() => this.state()?.token ?? null);
  readonly expiresAt = computed(() => this.state()?.expiresAt ?? null);
  readonly role = computed(() => this.state()?.role ?? null);
  readonly userId = computed(() => this.state()?.userId ?? null);
  readonly displayName = computed(() => this.state()?.fullName || this.state()?.email || 'Member');
  readonly isAuthenticated = computed(() => this.accessToken() !== null);
  readonly isVolunteer = computed(() => this.role() === 'Volunteer');
  readonly isEventStaff = computed(() => this.role() === 'Coordinator' || this.role() === 'Admin');
  readonly isAdmin = computed(() => this.role() === 'Admin');

  constructor() {
    this.destroyRef.onDestroy(() => this.stopTimer());
    this.restore();
  }

  /** POST /api/auth/login returns only Token and ExpiresAt; role comes from the JWT. */
  acceptLogin(response: LoginResponseDto): SessionState {
    const claims = decodeJwtClaims(response.token);
    return this.accept({
      token: response.token,
      expiresAt: response.expiresAt,
      userId: claims?.userId ?? null,
      role: claims?.role ?? null,
      fullName: claims?.fullName ?? '',
      email: claims?.email ?? '',
    });
  }

  /** Read-only token accessor used by the auth interceptor and route guards. */
  accessToken(): string | null {
    const current = this.state();
    return current && this.isUnexpired(current) ? current.token : null;
  }

  clear(): void {
    this.stopTimer();
    this.state.set(null);
    try {
      if (typeof sessionStorage !== 'undefined') sessionStorage.removeItem(STORAGE_KEY);
    } catch {
      // Storage may be disabled; in-memory clearing still applies.
    }
  }

  private accept(next: SessionState): SessionState {
    if (!next.token || !this.isUnexpired(next)) {
      throw new Error('The authentication response did not contain a valid session.');
    }
    this.stopTimer();
    this.state.set(next);
    this.persist(next);
    this.scheduleExpiry(next);
    return next;
  }

  private restore(): void {
    try {
      if (typeof sessionStorage === 'undefined') return;
      const raw = sessionStorage.getItem(STORAGE_KEY);
      if (!raw) return;
      const saved = JSON.parse(raw) as SessionState;
      if (saved && typeof saved.token === 'string' && typeof saved.expiresAt === 'string' && this.isUnexpired(saved)) {
        this.accept(saved);
      } else {
        this.clear();
      }
    } catch {
      this.clear();
    }
  }

  private isUnexpired(value: SessionState): boolean {
    const expires = Date.parse(value.expiresAt);
    const claims = decodeJwtClaims(value.token);
    const jwtExp = claims?.exp ? claims.exp * 1000 : Number.POSITIVE_INFINITY;
    const effective = Math.min(expires, jwtExp);
    return Number.isFinite(effective) && effective > Date.now();
  }

  private persist(value: SessionState): void {
    try {
      if (typeof sessionStorage !== 'undefined') sessionStorage.setItem(STORAGE_KEY, JSON.stringify(value));
    } catch {
      // In-memory session remains available.
    }
  }

  private scheduleExpiry(value: SessionState): void {
    const claims = decodeJwtClaims(value.token);
    const effective = Math.min(Date.parse(value.expiresAt), claims?.exp ? claims.exp * 1000 : Number.POSITIVE_INFINITY);
    const remaining = effective - Date.now();
    if (remaining <= 0) {
      this.clear();
      return;
    }
    this.expiryTimer = setTimeout(() => this.clear(), Math.min(remaining, 2_147_483_647));
  }

  private stopTimer(): void {
    if (this.expiryTimer !== undefined) clearTimeout(this.expiryTimer);
    this.expiryTimer = undefined;
  }
}
