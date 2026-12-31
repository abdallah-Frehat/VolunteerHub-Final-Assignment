import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../Environments/environment';
import { authInterceptor } from '../Interceptors/auth.interceptor';
import { SessionService } from './session.service';
import { testMyShift } from '../Core/test-events';
import { ApiClient } from './api-client';

describe('F27 / F33 ApiClient', () => {
  let api: ApiClient;
  let http: HttpTestingController;
  let session: SessionService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(ApiClient);
    http = TestBed.inject(HttpTestingController);
    session = TestBed.inject(SessionService);
    session.clear();
  });

  afterEach(() => {
    http.verify();
    session.clear();
  });

  it('uses the configured same-origin base and credential mode', () => {
    expect(environment.apiBaseUrl).toBe('/api');
    expect(environment.credentialsMode).toBe('same-origin');
    expect(environment.corsDecision).toBe('same-origin');
  });

  it('posts login with Email and Password to /api/auth/login', () => {
    api.login({ email: 'v@example.org', password: 'Pass1234' }).subscribe();
    const request = http.expectOne('/api/auth/login');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ email: 'v@example.org', password: 'Pass1234' });
    expect(request.request.withCredentials).toBe(false);
    request.flush({ token: 'jwt', expiresAt: '2100-01-01T00:00:00Z' });
  });

  it('posts register with Email, Password, FullName and PhoneNumber', () => {
    api
      .register({
        email: 'v@example.org',
        password: 'Pass1234',
        confirmPassword: 'Pass1234',
        fullName: 'Volunteer One',
        phoneNumber: '0790000000',
      })
      .subscribe();
    const request = http.expectOne('/api/auth/register');
    expect(request.request.body).toEqual({
      email: 'v@example.org',
      password: 'Pass1234',
      confirmPassword: 'Pass1234',
      fullName: 'Volunteer One',
      phoneNumber: '0790000000',
    });
    request.flush({
      fullName: 'Volunteer One',
      email: 'v@example.org',
      role: 'Volunteer',
      emailSent: true,
    });
  });

  it('maps every verified GET /api/events filter name to HttpParams', () => {
    api
      .getEvents({
        page: 2,
        pageSize: 25,
        search: 'garden',
        city: 'Amman',
        skillId: 3,
        fromDate: '2027-01-01',
        toDate: '2027-12-31',
        sortBy: 'startDate',
        sortDir: 'asc',
      })
      .subscribe();
    const request = http.expectOne(
      (req) =>
        req.method === 'GET' &&
        req.url === '/api/events' &&
        req.params.get('page') === '2' &&
        req.params.get('pageSize') === '25' &&
        req.params.get('search') === 'garden' &&
        req.params.get('city') === 'Amman' &&
        req.params.get('skillId') === '3' &&
        req.params.get('fromDate') === '2027-01-01' &&
        req.params.get('toDate') === '2027-12-31' &&
        req.params.get('sortBy') === 'startDate' &&
        req.params.get('sortDir') === 'asc',
    );
    request.flush({ items: [], page: 2, pageSize: 25, total: 0 });
  });

  it('omits empty query values', () => {
    api.getEvents({ page: 1, pageSize: 10, search: '', city: '' }).subscribe();
    const request = http.expectOne('/api/events?page=1&pageSize=10');
    expect(request.request.params.has('search')).toBe(false);
    request.flush({ items: [], page: 1, pageSize: 10, total: 0 });
  });

  it('calls only verified event, signup, dashboard and report controller routes', () => {
    api.getEvent(42).subscribe();
    http.expectOne('/api/events/42').flush({ id: 42 });

    api.signUpForShift(7).subscribe();
    const signup = http.expectOne('/api/shifts/7/signup');
    expect(signup.request.method).toBe('POST');
    expect(signup.request.body).toBeNull();
    signup.flush({ id: 1, shiftId: 7, status: 'Pending' });

    api.getEventsWithPendingSignups().subscribe();
    http.expectOne('/api/signups/pending-events').flush([]);
    api.getSignupRequests({ eventId: 42, status: 'Pending' }).subscribe();
    http.expectOne('/api/signups?eventId=42&status=Pending').flush({ items: [] });

    api.getDashboardKpis().subscribe();
    http.expectOne('/api/dashboard/kpis').flush({});

    api.getVolunteerHoursReport('2027-01-01', '2027-03-31').subscribe();
    http
      .expectOne('/api/reports/volunteer-hours?from=2027-01-01&to=2027-03-31')
      .flush([]);

    api.getMyHoursHistory().subscribe();
    http.expectOne('/api/volunteers/me/history').flush({});

    api.getAdminUsers({ search: 'a', page: 1 }).subscribe();
    http.expectOne('/api/admin/users?search=a&page=1').flush({ items: [] });
  });

  it('F43: sends only the given UTC days to GET /api/me/shifts and returns the DTO unchanged', () => {
    const row = testMyShift({ status: 'Rejected', decisionReason: 'Team is complete' });
    let received: unknown;
    api.getMyShifts().subscribe((value) => (received = value));
    const all = http.expectOne('/api/me/shifts');
    expect(all.request.method).toBe('GET');
    expect(all.request.params.keys()).toEqual([]);
    all.flush([row]);
    expect(received).toEqual([row]);

    api.getMyShifts({ from: '2027-01-01', to: '' }).subscribe();
    http.expectOne('/api/me/shifts?from=2027-01-01').flush([]);
    api.getMyShifts({ from: '2027-01-01', to: '2027-01-31' }).subscribe();
    http.expectOne('/api/me/shifts?from=2027-01-01&to=2027-01-31').flush([]);
  });

  it('does not offer fabricated /api/auth/me methods', () => {
    const methods = Object.getOwnPropertyNames(ApiClient.prototype);
    expect(methods).not.toContain('getMe');
    expect(methods).not.toContain('getCurrentUser');
  });
});
