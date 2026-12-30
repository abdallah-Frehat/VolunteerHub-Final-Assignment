import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { App } from './app';
import { routes } from './app.routes';
import { ToastService } from './Core/Services/toast.service';
import { testEvent } from './Core/test-events';
import { testToken } from './Core/test-jwt';
import { authInterceptor } from './Interceptors/auth.interceptor';
import { OverviewComponent } from './Pages/overview/overview.component';
import { SessionService } from './Services/session.service';
import { RoutePlaceholderComponent } from './Shared/Components/route-placeholder/route-placeholder.component';

describe('VolunteerHub foundation (Stage 1 & 2)', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter(routes),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    }).compileComponents();
    // F31 guards now gate the workspace; preserve the Stage 1–2 assertions
    // by running them with an authenticated Admin session seeded in the harness.
    const session = TestBed.inject(SessionService);
    session.clear();
    session.acceptLogin({ token: testToken('Admin'), expiresAt: '2100-01-01T00:00:00.000Z' });
  });

  /** Answers the GET /api/events (and signed-in skill list) requests of the public pages. */
  function flushEvents(items = [testEvent()]): void {
    const http = TestBed.inject(HttpTestingController);
    http.match('/api/skills').forEach((request) => request.flush([]));
    // The events page also reads the largest page once, for its City options.
    http
      .match((request) => request.url === '/api/events' && request.params.get('pageSize') === '50')
      .forEach((request) => request.flush({ items: [], page: 1, pageSize: 50, total: 0 }));
    http
      .expectOne((request) => request.url === '/api/events')
      .flush({ items, page: 1, pageSize: 10, total: items.length });
  }

  afterEach(() => {
    const http = TestBed.inject(HttpTestingController);
    // F60: every workspace page reads the header badge.
    http
      .match('/api/notifications/unread-count')
      .filter((request) => !request.cancelled)
      .forEach((request) => request.flush({ count: 0 }));
    http.verify();
    TestBed.inject(SessionService).clear();
  });

  it('creates the app with a functional toast container', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const toastService = TestBed.inject(ToastService);
    toastService.success('Toast works', 'Kit check');
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Toast works');
    toastService.clear();
  });

  it('renders the public landing page', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toContain(
      'Make time for your community',
    );
    expect(harness.routeNativeElement?.querySelector('app-public-header')).toBeTruthy();
    flushEvents();
    harness.detectChanges();
    expect(harness.routeNativeElement?.querySelectorAll('app-event-card').length).toBe(1);
  });

  it('navigates from home → events → dashboard without a full reload', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/');
    flushEvents();
    await harness.navigateByUrl('/events');
    flushEvents([1, 2, 3].map((id) => testEvent({ id })));
    harness.detectChanges();
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toContain(
      'Your next good thing starts here',
    );
    expect(harness.routeNativeElement?.querySelectorAll('app-event-card').length).toBe(3);

    await harness.navigateByUrl('/dashboard/ui-kit');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toContain(
      'Team workspace',
    );
    expect(harness.routeNativeElement?.querySelector('app-dashboard-sidebar')).toBeTruthy();
  });

  it('shows API events, then the shared empty state when the API returns none', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/events');
    const root = harness.routeNativeElement as HTMLElement;
    flushEvents();
    harness.detectChanges();
    expect(root.querySelectorAll('app-event-card').length).toBe(1);
    expect(root.textContent).toContain('1 event found');

    await harness.navigateByUrl('/events?search=nothing-matches');
    flushEvents([]);
    harness.detectChanges();
    expect(root.querySelectorAll('app-event-card').length).toBe(0);
    expect(root.querySelector('app-empty-state')).toBeTruthy();
  });

  it('F16: Profile Preview Form updates via [(ngModel)] and #ref reads and focuses the input', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/ui-kit');
    const component = harness.fixture.debugElement.query(By.directive(OverviewComponent))
      .componentInstance as OverviewComponent;
    const root = harness.routeNativeElement as HTMLElement;

    // 1. Form initially renders with local fixture values and a clear local-only label.
    const nameInput = root.querySelector('#nameInput, #profile-name') as HTMLInputElement;
    const bioInput = root.querySelector('#profile-bio') as HTMLTextAreaElement;
    expect(nameInput).toBeTruthy();
    expect(bioInput).toBeTruthy();
    expect(nameInput.value).toBe('Alex Example');
    expect(root.textContent).toContain('Local Profile Preview Form');
    expect(root.textContent).toContain('not a saved VolunteerHub profile');

    // 2. Typing updates the bound component state.
    nameInput.value = 'Samira Local';
    nameInput.dispatchEvent(new Event('input'));
    bioInput.value = 'Preview only — no backend.';
    bioInput.dispatchEvent(new Event('input'));
    harness.detectChanges();
    expect(component.profileDisplayName).toBe('Samira Local');
    expect(component.profileBio).toBe('Preview only — no backend.');

    // 3. The displayed live preview reflects the new value.
    expect(root.querySelector('.profile-preview')?.textContent).toContain('Samira Local');
    expect(root.querySelector('.profile-preview')?.textContent).toContain('Preview only — no backend.');

    // 4. The template-reference action reads the referenced value and calls focus().
    const inspectName = Array.from(root.querySelectorAll('button')).find((button) =>
      button.textContent?.includes('Inspect #nameInput'),
    ) as HTMLButtonElement;
    nameInput.blur();
    inspectName.click();
    harness.detectChanges();
    expect(component.refReadout()).toBe('#nameInput value: “Samira Local”');
    expect(root.textContent).toContain('#nameInput value: “Samira Local”');
    expect(root.ownerDocument.activeElement).toBe(nameInput);
  });

  it('shows the shared confirmation dialog and emits a toast', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/ui-kit');
    const root = harness.routeNativeElement as HTMLElement;

    const open = Array.from(root.querySelectorAll('button')).find((button) =>
      button.textContent?.includes('Open confirm dialog'),
    ) as HTMLButtonElement;
    open.click();
    harness.detectChanges();
    expect(root.querySelector('app-confirm-dialog')).toBeTruthy();

    const confirm = root.querySelector('app-confirm-dialog .btn-primary') as HTMLButtonElement;
    confirm.click();
    harness.detectChanges();
    expect(root.querySelector('app-confirm-dialog')).toBeNull();
    const toastService = TestBed.inject(ToastService);
    expect(toastService.items().some((item) => item.message === 'Local example action confirmed.'))
      .toBe(true);
    const appFixture = TestBed.createComponent(App);
    appFixture.detectChanges();
    expect(appFixture.nativeElement.textContent).toContain('Local example action confirmed.');
    toastService.clear();
  });

  it('falls back to the NotFound page for unknown URLs', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/does-not-exist');
    expect(harness.routeNativeElement?.textContent).toContain('404');
  });

  it('F24: renders breadcrumbs that reflect public, dashboard and nested routes', async () => {
    const harness = await RouterTestingHarness.create();
    const crumbs = () =>
      Array.from<HTMLElement>(
        harness.fixture.nativeElement.querySelectorAll('app-breadcrumbs .vh-breadcrumbs li'),
      ).map((item) => item.textContent?.trim());

    await harness.navigateByUrl('/events');
    flushEvents();
    harness.detectChanges();
    expect(crumbs()).toEqual(['Public site', 'Events']);

    await harness.navigateByUrl('/dashboard');
    harness.detectChanges();
    expect(crumbs()).toEqual(['Workspace', 'Overview']);
    const http = TestBed.inject(HttpTestingController);
    http.match((request) => request.url.startsWith('/api/dashboard/')).forEach((request) => request.flush([]));

    await harness.navigateByUrl('/dashboard/coordinator/events');
    harness.detectChanges();
    expect(crumbs()).toEqual(['Workspace', 'Coordinator', 'Manage events']);
    flushEvents([]);

    await harness.navigateByUrl('/dashboard/admin/users');
    harness.detectChanges();
    expect(crumbs()).toEqual(['Workspace', 'Admin', 'Users and roles']);
    http
      .expectOne((request) => request.url === '/api/admin/users')
      .flush({ items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0 });

    await harness.navigateByUrl('/dashboard/unknown-child');
    harness.detectChanges();
    expect(crumbs()).toEqual(['Workspace', 'Not found']);
  });

  it('F24: resolves event detail, sign-in, workspace and unknown routes', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/events/42');
    const root = harness.routeNativeElement as HTMLElement;
    TestBed.inject(HttpTestingController)
      .expectOne('/api/events/42')
      .flush(
        { statusCode: 404, title: 'Not found', message: 'Event not found.' },
        { status: 404, statusText: 'Not Found' },
      );
    harness.detectChanges();
    // F36: a missing record shows the not-found page.
    expect(root.querySelector('app-event-not-found h1')?.textContent).toContain('Event not found');

    await harness.navigateByUrl('/auth/login');
    expect((harness.routeNativeElement as HTMLElement).textContent).toContain('Sign in');
    // F28 / F38: the real auth form, without internal mission labels.
    expect((harness.routeNativeElement as HTMLElement).querySelector('#login-email')).toBeTruthy();
    expect((harness.routeNativeElement as HTMLElement).textContent).not.toContain('F28');

    // F60: notifications open from the bell, so an old link to the page lands on the overview.
    await harness.navigateByUrl('/dashboard/notifications');
    expect(TestBed.inject(Router).url).toBe('/dashboard');
    TestBed.inject(HttpTestingController)
      .match((request) => request.url.startsWith('/api/dashboard/'))
      .forEach((request) => request.flush([]));

    await harness.navigateByUrl('/dashboard/unknown-child');
    expect((harness.routeNativeElement as HTMLElement).textContent).toContain('404');
  });

  it('F24: a planned screen is labelled and never shows demo records', () => {
    const fixture = TestBed.createComponent(RoutePlaceholderComponent);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('NOT YET IMPLEMENTED');
  });

  it('F24: defines lazy public, dashboard, coordinator and admin sections with route data', () => {
    const publicParent = routes.find((route) => route.path === '');
    const dashboardParent = routes.find((route) => route.path === 'dashboard');
    expect(publicParent?.loadComponent).toBeTypeOf('function');
    expect(dashboardParent?.loadComponent).toBeTypeOf('function');
    expect(publicParent?.data?.['breadcrumb']).toBe('Public site');
    expect(dashboardParent?.data?.['breadcrumb']).toBe('Workspace');
    expect(publicParent?.children?.some((route) => route.path === 'auth/login')).toBe(true);
    expect(publicParent?.children?.some((route) => route.path === 'events/:id')).toBe(true);
    expect(dashboardParent?.children?.some((route) => route.path === 'coordinator')).toBe(true);
    expect(dashboardParent?.children?.some((route) => route.path === 'admin')).toBe(true);
    expect(dashboardParent?.children?.some((route) => route.path === '**')).toBe(true);
    expect(routes.some((route) => route.path === '**')).toBe(true);
  });
});
