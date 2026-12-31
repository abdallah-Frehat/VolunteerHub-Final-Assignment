import { HttpRequest, provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../app.routes';
import { ToastService } from '../Core/Services/toast.service';
import { testEvent, testShift } from '../Core/test-events';
import { testToken } from '../Core/test-jwt';
import { authInterceptor } from '../Interceptors/auth.interceptor';
import { errorInterceptor } from '../Interceptors/error.interceptor';
import { SessionService } from '../Services/session.service';

describe('F35–F38 public discovery', () => {
  let http: HttpTestingController;
  let router: Router;
  let session: SessionService;
  let harness: RouterTestingHarness;

  const root = () => harness.routeNativeElement as HTMLElement;
  /** The City options come from a second read of the same endpoint, with the largest page. */
  const isCityRead = (req: HttpRequest<unknown>) =>
    req.url === '/api/events' && req.params.get('pageSize') === '50';
  const events = (): TestRequest =>
    http.expectOne((req) => req.url === '/api/events' && !isCityRead(req));
  const click = (text: string) => {
    const target = [...root().querySelectorAll('button')].find((b) =>
      b.textContent?.includes(text),
    );
    expect(target, `button "${text}"`).toBeTruthy();
    target?.click();
  };

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(withInterceptors([authInterceptor, errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    session = TestBed.inject(SessionService);
    session.clear();
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => {
    // F60: every workspace page reads the header badge.
    http
      .match('/api/notifications/unread-count')
      .filter((request) => !request.cancelled)
      .forEach((request) => request.flush({ count: 0 }));
    http
      .match(isCityRead)
      .filter((request) => !request.cancelled)
      .forEach((request) => request.flush({ items: [], page: 1, pageSize: 50, total: 0 }));
    http.verify();
    session.clear();
  });

  it('F35: pages through server results without slicing them', async () => {
    await harness.navigateByUrl('/events?city=Amman');
    const first = events();
    expect(first.request.headers.has('Authorization')).toBe(false);
    first.flush({ items: [testEvent()], page: 1, pageSize: 10, total: 21 });
    harness.detectChanges();
    expect(root().textContent).toContain('21 events found');
    expect(root().textContent).toContain('Page 1 of 3');

    click('Next');
    await vi.waitFor(() => expect(router.url).toContain('page=2'));
    const second = events();
    expect(second.request.params.get('page')).toBe('2');
    expect(second.request.params.get('city')).toBe('Amman');
    second.flush({ items: [testEvent({ id: 43 })], page: 2, pageSize: 10, total: 21 });
  });

  it('F35: changing skill, sort and page size each sends a new request', async () => {
    await harness.navigateByUrl('/events');
    const flush = (request: TestRequest) => {
      request.flush({
        items: [testEvent({ requiredSkills: [{ id: 3, name: 'First aid' }] })],
        page: 1,
        pageSize: 10,
        total: 1,
      });
      harness.detectChanges();
    };
    flush(events());

    for (const [selector, value, param, expected] of [
      ['#q-skill', '3', 'skillId', '3'],
      ['#q-sort', 'newest:desc', 'sortBy', 'newest'],
      ['#q-size', '20', 'pageSize', '20'],
    ]) {
      const select = root().querySelector(selector) as HTMLSelectElement;
      select.value = value;
      select.dispatchEvent(new Event('change', { bubbles: true }));
      await vi.waitFor(() => expect(router.url).toContain(`${param}=${expected}`));
      const request = events();
      expect(request.request.params.get(param)).toBe(expected);
      flush(request);
    }
  });

  it('F35: offers every city that has events, and shows its events as soon as it is chosen', async () => {
    await harness.navigateByUrl('/events');
    events().flush({ items: [testEvent()], page: 1, pageSize: 10, total: 51 });
    http.expectOne(isCityRead).flush({
      items: [testEvent({ city: 'Zarqa' }), testEvent({ city: 'Amman' }), testEvent({ city: 'amman ' })],
      page: 1,
      pageSize: 50,
      total: 51,
    });
    const rest = http.expectOne(isCityRead);
    expect(rest.request.params.get('page')).toBe('2');
    rest.flush({ items: [testEvent({ city: 'Irbid' })], page: 2, pageSize: 50, total: 51 });
    harness.detectChanges();
    const select = root().querySelector('#q-city') as HTMLSelectElement;
    expect([...select.options].map((option) => option.text)).toEqual(['Any city', 'Amman', 'Irbid', 'Zarqa']);

    select.value = 'Irbid';
    select.dispatchEvent(new Event('change', { bubbles: true }));
    await vi.waitFor(() => expect(router.url).toContain('city=Irbid'));
    const request = events();
    expect(request.request.params.get('city')).toBe('Irbid');
    request.flush({ items: [], page: 1, pageSize: 10, total: 0 });
    harness.detectChanges();
    // Filtering does not shorten the choices.
    expect(select.options).toHaveLength(4);
    expect(select.value).toBe('Irbid');
  });

  it('F35: a shared link keeps its city selected, whatever its spelling', async () => {
    await harness.navigateByUrl('/events?city=amman');
    events().flush({ items: [testEvent()], page: 1, pageSize: 10, total: 1 });
    harness.detectChanges();
    const select = root().querySelector('#q-city') as HTMLSelectElement;
    expect(select.selectedOptions[0].text).toBe('Amman');
    expect(select.options).toHaveLength(2);
  });

  it('F28: signs out from the public header', async () => {
    const header = () => harness.fixture.nativeElement.querySelector('app-public-header') as HTMLElement;
    await harness.navigateByUrl('/about');
    expect(header().textContent).not.toContain('Sign out');
    session.acceptLogin({ token: testToken('Volunteer'), expiresAt: '2100-01-01T00:00:00Z' });
    harness.detectChanges();
    [...header().querySelectorAll('button')]
      .find((button) => button.textContent?.trim() === 'Sign out')
      ?.click();
    const request = http.expectOne('/api/auth/logout');
    expect(request.request.headers.has('Authorization')).toBe(true);
    request.flush(null);
    expect(session.isAuthenticated()).toBe(false);
    await vi.waitFor(() => expect(router.url).toBe('/auth/login'));
    harness.detectChanges();
    expect(header().textContent).toContain('Sign in');
  });

  it('F38: explains the way from an account to credited hours', async () => {
    await harness.navigateByUrl('/about');
    expect([...root().querySelectorAll('.flow h2')].map((item) => item.textContent)).toEqual([
      'Create an account or sign in',
      'Pick a shift',
      'A coordinator replies',
      'Check in on the day',
      'Your hours add up',
    ]);
    expect(root().querySelector('a.btn[href="/auth/register"]')).toBeTruthy();
  });

  it('F35: clears every filter from the URL', async () => {
    await harness.navigateByUrl('/events?search=x&city=Amman&skillId=3');
    events().flush({ items: [], page: 1, pageSize: 10, total: 0 });
    harness.detectChanges();
    click('Clear filters');
    await vi.waitFor(() => expect(router.url).not.toContain('city'));
    expect(router.url).not.toContain('search');
    const request = events();
    expect(request.request.params.has('skillId')).toBe(false);
    request.flush({ items: [], page: 1, pageSize: 10, total: 0 });
  });

  it('F35: requests the protected skill list only for signed-in users', async () => {
    session.acceptLogin({ token: testToken('Volunteer'), expiresAt: '2100-01-01T00:00:00Z' });
    await harness.navigateByUrl('/events');
    http.expectOne('/api/skills').flush([{ id: 9, name: 'Driving' }]);
    events().flush({ items: [], page: 1, pageSize: 10, total: 0 });
    harness.detectChanges();
    expect(root().querySelector('#q-skill')?.textContent).toContain('Driving');
  });

  it('F37: home and list show loading, error with retry, then content', async () => {
    for (const url of ['/', '/events']) {
      await harness.navigateByUrl(url);
      harness.detectChanges();
      expect(root().querySelector('app-skeleton-list')).toBeTruthy();
      events().flush('down', { status: 503, statusText: 'Unavailable' });
      harness.detectChanges();
      expect(root().querySelector('app-empty-state')?.textContent).toContain('could not be loaded');
      expect(root().textContent).not.toContain('/api/events');

      click('Try again');
      events().flush({ items: [testEvent()], page: 1, pageSize: 10, total: 1 });
      harness.detectChanges();
      expect(root().querySelector('app-event-card')?.textContent).toContain('Spring clean-up');
    }
  });

  it('F37: replaces a failed cover image and never leaves a broken one', async () => {
    await harness.navigateByUrl('/events');
    events().flush({
      items: [testEvent({ coverImageUrl: 'https://img.example/broken.jpg' })],
      page: 1,
      pageSize: 10,
      total: 1,
    });
    harness.detectChanges();
    const image = () => root().querySelector('app-event-card img') as HTMLImageElement | null;
    expect(image()?.getAttribute('src')).toBe('https://img.example/broken.jpg');
    image()?.dispatchEvent(new Event('error'));
    harness.detectChanges();
    expect(image()?.getAttribute('src')).toBe('/images/community.svg');
    image()?.dispatchEvent(new Event('error'));
    harness.detectChanges();
    expect(image()).toBeNull();
  });

  it('F36: renders the record and backend place counts from a direct URL', async () => {
    await harness.navigateByUrl('/events/42');
    http.expectOne('/api/events/42').flush(
      testEvent({
        requiredSkills: [{ id: 3, name: 'First aid' }],
        shifts: [testShift({ capacity: 5, approvedSignups: 1, placesLeft: 4 })],
      }),
    );
    harness.detectChanges();
    const text = root().textContent?.replace(/\s+/g, ' ');
    expect(root().querySelector('h1')?.textContent).toContain('Spring clean-up');
    expect(text).toContain('City park, Amman');
    expect(text).toContain('First aid');
    expect(text).toContain('4 of 5 places left · 1 approved');
  });

  it('F36: a malformed id shows not found without calling the API', async () => {
    await harness.navigateByUrl('/events/abc');
    harness.detectChanges();
    expect(root().querySelector('app-event-not-found')).toBeTruthy();
  });

  it('F36 / F37: a failed detail request can be retried', async () => {
    await harness.navigateByUrl('/events/42');
    http.expectOne('/api/events/42').flush(null, { status: 500, statusText: 'Error' });
    harness.detectChanges();
    expect(root().querySelector('app-event-not-found')).toBeNull();
    click('Try again');
    http.expectOne('/api/events/42').flush(testEvent());
    harness.detectChanges();
    expect(root().querySelector('h1')?.textContent).toContain('Spring clean-up');
  });

  describe('F38 auth and About', () => {
    const fill = (selector: string, value: string) => {
      const input = root().querySelector(selector) as HTMLInputElement;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    const submit = () => root().querySelector('form')?.dispatchEvent(new Event('submit'));

    it('validates, shows the backend login error, then opens the requested page', async () => {
      await harness.navigateByUrl('/auth/login?returnUrl=%2Fabout');
      submit();
      harness.detectChanges();
      expect(root().textContent).toContain('Enter a valid email address.');
      http.expectNone('/api/auth/login');

      fill('#login-email', 'v@example.org');
      fill('#login-password', 'Example-Pass1');
      submit();
      harness.detectChanges();
      expect((root().querySelector('button[type="submit"]') as HTMLButtonElement).disabled).toBe(
        true,
      );
      http
        .expectOne('/api/auth/login')
        .flush(
          { statusCode: 401, title: 'Unauthorized', message: 'Invalid Email Or Password' },
          { status: 401, statusText: 'Unauthorized' },
        );
      harness.detectChanges();
      expect(root().querySelector('[role="alert"]')?.textContent).toBe('Invalid Email Or Password');
      const toasts = TestBed.inject(ToastService).items();
      expect(toasts.at(-1)?.message).toContain('Check your email and password');
      expect(toasts.some((item) => item.message.includes('session'))).toBe(false);

      submit();
      http
        .expectOne('/api/auth/login')
        .flush({ token: testToken('Volunteer'), expiresAt: '2100-01-01T00:00:00Z' });
      await vi.waitFor(() => expect(router.url).toBe('/about'));
      harness.detectChanges();
      expect(root().textContent).not.toMatch(/stage|foundation|preview|demo/i);
    });

    it('blocks mismatched passwords, then registers and signs in with the emailed code', async () => {
      await harness.navigateByUrl('/auth/register');
      submit();
      harness.detectChanges();
      expect(root().querySelector('#reg-confirm')?.parentElement?.textContent).toContain(
        'Confirm your password.',
      );
      http.expectNone('/api/auth/register');

      fill('#reg-name', 'Volunteer One');
      fill('#reg-phone', '0790000000');
      fill('#reg-email', 'v@example.org');
      fill('#reg-password', 'Example-Pass1');
      fill('#reg-confirm', 'different');
      submit();
      harness.detectChanges();
      expect(root().textContent).toContain('Passwords do not match.');
      http.expectNone('/api/auth/register');

      fill('#reg-confirm', 'Example-Pass1');
      submit();
      const request = http.expectOne('/api/auth/register');
      expect(Object.keys(request.request.body).sort()).toEqual([
        'confirmPassword',
        'email',
        'fullName',
        'password',
        'phoneNumber',
      ]);
      request.flush({
        fullName: 'Volunteer One',
        email: 'v@example.org',
        role: 'Volunteer',
        emailSent: true,
      });
      harness.detectChanges();
      expect(session.isAuthenticated()).toBe(false);
      expect(root().textContent).toContain('We sent a 6-digit code to v@example.org');

      fill('#email-code', '12');
      submit();
      harness.detectChanges();
      expect(root().textContent).toContain('Enter the 6 digits');
      http.expectNone('/api/auth/verify-email');

      fill('#email-code', '111111');
      submit();
      http
        .expectOne('/api/auth/verify-email')
        .flush(
          { statusCode: 400, title: 'Bad Request', message: 'This code is not correct.' },
          { status: 400, statusText: 'Bad Request' },
        );
      harness.detectChanges();
      expect(root().querySelector('[role="alert"]')?.textContent).toBe('This code is not correct.');
      expect(session.isAuthenticated()).toBe(false);

      fill('#email-code', '123456');
      submit();
      const verify = http.expectOne('/api/auth/verify-email');
      expect(verify.request.body).toEqual({ email: 'v@example.org', code: '123456' });
      verify.flush(null);
      // The password typed a moment ago signs in; it is not asked for twice.
      const login = http.expectOne('/api/auth/login');
      expect(login.request.body).toEqual({ email: 'v@example.org', password: 'Example-Pass1' });
      login.flush({ token: testToken('Volunteer'), expiresAt: '2100-01-01T00:00:00Z' });
      await vi.waitFor(() => expect(router.url).toBe('/dashboard'));
      // The address changes just before the page is created and asks for its data.
      const history = await vi.waitFor(() => http.expectOne('/api/volunteers/me/history'));
      history.flush({ totalCreditedHours: 0, attendedShiftsCount: 0, attendedShifts: [] });
      http.expectOne('/api/me/shifts').flush([]);
    });

    it('asks for a code when the email is not confirmed, and says when none was sent', async () => {
      await harness.navigateByUrl('/auth/login');
      fill('#login-email', 'v@example.org');
      fill('#login-password', 'Example-Pass1');
      submit();
      http
        .expectOne('/api/auth/login')
        .flush(
          { statusCode: 403, title: 'Email Not Verified', message: 'Confirm your email.' },
          { status: 403, statusText: 'Forbidden' },
        );
      const send = (emailSent: boolean) => {
        const request = http.expectOne('/api/auth/resend-verification');
        expect(request.request.body).toEqual({ email: 'v@example.org' });
        request.flush({ emailSent });
        harness.detectChanges();
      };
      send(false);
      expect(TestBed.inject(ToastService).items()).toEqual([]);
      expect(root().textContent).toContain('we could not send the code to v@example.org');
      expect(session.isAuthenticated()).toBe(false);

      const resend = [...root().querySelectorAll('button')].find((b) => /new code/.test(b.textContent!))!;
      expect(resend.disabled).toBe(false);
      resend.click();
      send(true);
      expect(root().textContent).toContain('We sent a 6-digit code');
      expect(resend.disabled).toBe(true);
    });
  });
});
