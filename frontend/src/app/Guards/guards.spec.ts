import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../app.routes';
import { testToken } from '../Core/test-jwt';
import { authInterceptor } from '../Interceptors/auth.interceptor';
import { Role } from '../Models';
import { SessionService } from '../Services/session.service';
import { authGuard } from './auth.guard';
import { roleGuard } from './role.guard';

describe('F31 authGuard and roleGuard', () => {
  let session: SessionService;
  let router: Router;
  let http: HttpTestingController;

  const signIn = (role: Role) => {
    session.clear();
    session.acceptLogin({ token: testToken(role), expiresAt: '2100-01-01T00:00:00.000Z' });
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    }).compileComponents();
    session = TestBed.inject(SessionService);
    router = TestBed.inject(Router);
    http = TestBed.inject(HttpTestingController);
    session.clear();
  });

  afterEach(() => {
    // F60: every workspace page reads the header badge.
    http
      .match('/api/notifications/unread-count')
      .filter((request) => !request.cancelled)
      .forEach((request) => request.flush({ count: 0 }));
    http.verify();
    session.clear();
  });

  it('redirects anonymous workspace visits to login with returnUrl', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/coordinator/events');
    expect(router.url).toBe('/auth/login?returnUrl=%2Fdashboard%2Fcoordinator%2Fevents');
    expect(harness.routeNativeElement?.textContent).toContain('Sign in');

    const guardResult = TestBed.runInInjectionContext(() =>
      authGuard({} as never, { url: '/dashboard' } as never),
    );
    expect(guardResult.toString()).toContain('/auth/login');
  });

  it('redirects wrong-role visits to access-denied and never grants access', async () => {
    signIn('Volunteer');
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/coordinator/events');
    expect(router.url).toBe('/access-denied?required=Coordinator,Admin');
    expect(harness.routeNativeElement?.textContent).toContain('Access denied');

    await harness.navigateByUrl('/dashboard/admin/users');
    expect(router.url).toBe('/access-denied?required=Admin');
    expect(harness.routeNativeElement?.textContent).toContain('Volunteer');

    const adminResult = TestBed.runInInjectionContext(() =>
      roleGuard('Admin')({} as never, { url: '/dashboard/admin/users' } as never),
    );
    expect(adminResult.toString()).toContain('/access-denied');

    // F43: the permitted Volunteer route renders the real page.
    await harness.navigateByUrl('/dashboard/my-shifts');
    expect(router.url).toBe('/dashboard/my-shifts');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('My shifts');
    http.expectOne('/api/me/shifts').flush([]);
  });

  it('allows EventStaff coordinator routes but blocks Admin routes for Coordinator', async () => {
    signIn('Coordinator');
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/coordinator/events');
    expect(router.url).toBe('/dashboard/coordinator/events');
    expect(harness.fixture.nativeElement.textContent).toContain('Manage events');
    expect(harness.fixture.nativeElement.textContent).not.toContain('Users and roles');
    http
      .expectOne((request) => request.url === '/api/events')
      .flush({ items: [], page: 1, pageSize: 50, total: 0 });

    await harness.navigateByUrl('/dashboard/admin/users');
    expect(router.url).toBe('/access-denied?required=Admin');
  });

  it('allows Admin routes and derives sidebar links from the session, with no demo authority', async () => {
    signIn('Admin');
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard');
    expect(router.url).toBe('/dashboard');
    const sidebar = harness.fixture.nativeElement.querySelector('app-dashboard-sidebar') as HTMLElement;
    expect(sidebar.textContent).toContain('Users and roles');
    expect(sidebar.textContent).toContain('Manage skills');
    expect(sidebar.textContent).toContain('Role: Admin');
    expect(sidebar.querySelector('select')).toBeNull();
    expect(sidebar.textContent).not.toContain('Layout preview');
    http.match((request) => request.url.startsWith('/api/dashboard/')).forEach((request) => request.flush([]));
  });
});
