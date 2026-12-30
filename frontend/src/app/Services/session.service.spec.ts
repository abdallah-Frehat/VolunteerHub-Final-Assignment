import { TestBed } from '@angular/core/testing';
import { testToken } from '../Core/test-jwt';
import { SessionService, decodeJwtClaims } from './session.service';

describe('F28 SessionService', () => {
  let session: SessionService;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    session = TestBed.inject(SessionService);
    session.clear();
  });

  afterEach(() => session.clear());

  it('decodes role, user id and expiry from the backend JWT claims', () => {
    const claims = decodeJwtClaims(testToken('Volunteer'));
    expect(claims?.role).toBe('Volunteer');
    expect(claims?.userId).toBe(7);
    expect(claims?.exp).toBeGreaterThan(0);
    expect(decodeJwtClaims('not-a-jwt')).toBeNull();
  });

  it('accepts login with Token and ExpiresAt and derives role from the JWT', () => {
    const state = session.acceptLogin({
      token: testToken('Coordinator'),
      expiresAt: '2100-01-01T00:00:00.000Z',
    });
    expect(state.role).toBe('Coordinator');
    expect(session.isAuthenticated()).toBe(true);
    expect(session.isEventStaff()).toBe(true);
    expect(session.isAdmin()).toBe(false);
    expect(session.accessToken()).toBe(state.token);
  });

  it('clears state and storage on logout and rejects expired sessions', () => {
    session.acceptLogin({
      token: testToken('Admin'),
      expiresAt: '2100-01-01T00:00:00.000Z',
    });
    expect(session.isAuthenticated()).toBe(true);
    session.clear();
    expect(session.session()).toBeNull();
    expect(session.accessToken()).toBeNull();
    expect(session.isAuthenticated()).toBe(false);

    expect(() =>
      session.acceptLogin({
        token: testToken('Admin'),
        expiresAt: '2000-01-01T00:00:00.000Z',
      }),
    ).toThrow(/valid session/);
  });
});
