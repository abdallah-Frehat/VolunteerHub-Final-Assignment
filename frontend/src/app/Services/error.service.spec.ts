import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ToastService } from '../Core/Services/toast.service';
import { testToken } from '../Core/test-jwt';
import { ErrorService } from './error.service';
import { SessionService } from './session.service';

const backendError = (status: number, title: string, message: string, url?: string) =>
  new HttpErrorResponse({
    status,
    url,
    statusText: title,
    error: { statusCode: status, title, message },
  });

describe('F30 ErrorService', () => {
  let errors: ErrorService;
  let session: SessionService;
  let toast: ToastService;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    errors = TestBed.inject(ErrorService);
    session = TestBed.inject(SessionService);
    toast = TestBed.inject(ToastService);
    session.clear();
    toast.clear();
  });

  afterEach(() => {
    session.clear();
    toast.clear();
  });

  it('maps every documented status to the backend message and a recovery action', () => {
    for (const status of [400, 401, 403, 404, 409]) {
      const info = errors.describe(
        backendError(status, `Title ${status}`, `Backend message ${status}`),
      );
      expect(info.status).toBe(status);
      expect(info.title).toBe(`Title ${status}`);
      expect(info.message).toBe(`Backend message ${status}`);
      expect(info.recovery.length).toBeGreaterThan(10);
    }
  });

  it('reports readable toasts and inline notices and clears the session on 401', () => {
    session.acceptLogin({
      token: testToken('Admin'),
      expiresAt: '2100-01-01T00:00:00.000Z',
    });
    const info = errors.report(backendError(401, 'Unauthorized', 'Token expired'));
    expect(info.message).toBe('Token expired');
    expect(info.recovery).toContain('Sign in again');
    expect(errors.notice()?.status).toBe(401);
    expect(session.session()).toBeNull();
    expect(toast.items().some((item) => item.message.includes('Token expired'))).toBe(true);
    errors.dismiss();
    expect(errors.notice()).toBeNull();
  });

  it('explains a rejected login without mentioning a session', () => {
    const error = backendError(401, 'Unauthorized', 'Invalid Email Or Password', '/api/auth/login');
    const info = errors.report(error);
    expect(info.message).toBe('Invalid Email Or Password');
    expect(info.recovery).toBe('Check your email and password, then try again.');
    expect(toast.items().some((item) => /session/i.test(item.message))).toBe(false);
  });

  it('keeps a valid session when another login attempt is rejected', () => {
    session.acceptLogin({ token: testToken('Volunteer'), expiresAt: '2100-01-01T00:00:00.000Z' });
    errors.report(
      backendError(401, 'Unauthorized', 'Invalid Email Or Password', 'https://host.test/api/auth/login'),
    );
    expect(session.isAuthenticated()).toBe(true);
  });

  it('mentions a cleared session only when there was one, also when reported twice', () => {
    const anonymous = errors.report(backendError(401, 'Unauthorized', 'Sign in', '/api/skills'));
    expect(anonymous.recovery).toBe('Sign in to continue.');

    session.acceptLogin({ token: testToken('Volunteer'), expiresAt: '2100-01-01T00:00:00.000Z' });
    const expired = backendError(401, 'Unauthorized', 'Token expired', '/api/skills');
    expect(errors.report(expired).recovery).toContain('Your session was cleared');
    expect(errors.report(expired).recovery).toContain('Your session was cleared');
    expect(session.session()).toBeNull();
  });

  it('keeps the session for 403 and explains unreachable API (status 0)', () => {
    session.acceptLogin({
      token: testToken('Volunteer'),
      expiresAt: '2100-01-01T00:00:00.000Z',
    });
    errors.report(backendError(403, 'Forbidden', 'EventStaff policy required'));
    expect(session.isAuthenticated()).toBe(true);
    expect(errors.notice()?.recovery).toContain('Admin');

    const offline = errors.describe(new HttpErrorResponse({ status: 0 }));
    expect(offline.title).toBe('API unreachable');
    expect(offline.message).toContain('Cannot reach the API');
  });
});
