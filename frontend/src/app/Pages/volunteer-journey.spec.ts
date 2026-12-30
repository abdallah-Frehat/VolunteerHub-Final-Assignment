import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../app.routes';
import { parseCheckInLink } from '../Core/check-in-link';
import { isCancellable, shiftAvailability } from '../Core/shift-eligibility';
import { testEvent, testMyShift, testShift } from '../Core/test-events';
import { testToken } from '../Core/test-jwt';
import { authInterceptor } from '../Interceptors/auth.interceptor';
import { errorInterceptor } from '../Interceptors/error.interceptor';
import { MyShiftItemDto, Role, SignupStatus } from '../Models';
import { ToastService } from '../Core/Services/toast.service';
import { SessionService } from '../Services/session.service';

const signup = (status: SignupStatus = 'Pending') => ({
  id: 11,
  shiftId: 7,
  userId: 7,
  status,
  signedUpAt: '2026-12-01T10:00:00Z',
  decisionReason: null,
});
const failure = (status: number, message: string) =>
  [{ statusCode: status, title: 'Error', message }, { status, statusText: 'Error' }] as const;

describe('F39–F44 Volunteer journey', () => {
  let http: HttpTestingController;
  let router: Router;
  let session: SessionService;
  let harness: RouterTestingHarness;

  const root = () => harness.routeNativeElement as HTMLElement;
  const text = () => root().textContent?.replace(/\s+/g, ' ') ?? '';
  const button = (label: string, scope = '') =>
    [...root().querySelectorAll<HTMLButtonElement>(`${scope} button`)].find(
      (item) => item.textContent?.trim() === label,
    );
  const signIn = (role: Role) =>
    session.acceptLogin({ token: testToken(role), expiresAt: '2100-01-01T00:00:00Z' });

  const flushMine = (rows: MyShiftItemDto[] = []) => http.expectOne('/api/me/shifts').flush(rows);

  async function openEvent(
    event = testEvent({ shifts: [testShift()] }),
    mine: MyShiftItemDto[] = [],
  ): Promise<void> {
    await harness.navigateByUrl('/events/42');
    http.expectOne('/api/events/42').flush(event);
    // Only a Volunteer session may call the VolunteerOnly endpoint.
    if (session.role() === 'Volunteer') flushMine(mine);
    else http.expectNone('/api/me/shifts');
    harness.detectChanges();
  }

  async function requestShift(): Promise<void> {
    signIn('Volunteer');
    await openEvent();
    button('Request shift')?.click();
    http.expectOne('/api/shifts/7/signup').flush(signup(), { status: 201, statusText: 'Created' });
    http.expectOne('/api/events/42').flush(testEvent({ shifts: [testShift()] }));
    flushMine([testMyShift()]);
    harness.detectChanges();
  }

  async function openMyShifts(rows: MyShiftItemDto[], url = '/dashboard/my-shifts'): Promise<void> {
    if (!session.isAuthenticated()) signIn('Volunteer');
    await harness.navigateByUrl(url);
    http.expectOne((req) => req.url === '/api/me/shifts').flush(rows);
    harness.detectChanges();
  }

  const dialog = () => root().querySelector('app-confirm-dialog-shell') as HTMLElement;

  function openShift(index = 0): void {
    root().querySelectorAll<HTMLElement>('app-my-shifts .shift')[index].click();
    harness.detectChanges();
  }

  function confirmCancel(): void {
    button('Cancel request')?.click();
    harness.detectChanges();
    button('Cancel request', 'app-confirm-dialog')?.click();
  }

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
    http.verify();
    session.clear();
  });

  it('F39: derives availability from status, start time and places left', () => {
    const now = Date.parse('2099-03-01T08:00:00Z');
    const future = testShift({ startTime: '2099-03-01T08:00:01Z' });
    expect(shiftAvailability('Published', future, now)).toBe('available');
    expect(shiftAvailability('Published', testShift(), now)).toBe('started');
    expect(shiftAvailability('Published', { ...future, placesLeft: 0 }, now)).toBe('full');
    for (const status of ['Draft', 'Completed', 'Cancelled'] as const) {
      expect(shiftAvailability(status, future, now)).toBe('not-published');
    }
  });

  it('F39: offers the action only on eligible shifts and explains the others', async () => {
    signIn('Volunteer');
    await openEvent(
      testEvent({
        shifts: [
          testShift(),
          testShift({ id: 8, placesLeft: 0 }),
          testShift({ id: 9, startTime: '2020-01-01T08:00:00Z' }),
        ],
      }),
    );
    expect(root().querySelectorAll('app-shift-choice').length).toBe(3);
    expect(root().querySelectorAll('app-shift-choice button').length).toBe(1);
    expect(text()).toContain('All places are filled.');
    expect(text()).toContain('This shift has already started.');
  });

  it('offers the group of an event only with an approved sign-up', async () => {
    const link = () => root().querySelector<HTMLAnchorElement>('a[href="https://t.me/team"]');
    signIn('Volunteer');
    const event = testEvent({ shifts: [testShift()] });
    await openEvent(event, [
      testMyShift(),
      testMyShift({ shiftSignupId: 12, eventId: 43, status: 'Approved', groupLink: 'https://t.me/team' }),
    ]);
    // The approved sign-up belongs to another event.
    expect(link()).toBeNull();

    await harness.navigateByUrl('/about');
    await openEvent(event, [testMyShift({ status: 'Approved', groupLink: 'https://t.me/team' })]);
    expect(link()?.textContent?.trim()).toBe('Join group');
    expect(link()?.rel).toContain('noopener');

    await openMyShifts([testMyShift({ status: 'Approved', groupLink: 'https://t.me/team' })]);
    openShift();
    expect(link()?.textContent?.trim()).toBe('Join group');
  });

  it('F39 / F40: anonymous visitors sign in first and staff cannot request', async () => {
    await openEvent();
    expect(root().querySelector('app-shift-choice a')?.getAttribute('href')).toBe(
      '/auth/login?returnUrl=%2Fevents%2F42',
    );
    signIn('Coordinator');
    harness.detectChanges();
    expect(root().querySelector('app-shift-choice button')).toBeNull();
    expect(text()).toContain('Only Volunteer accounts can request shifts.');
  });

  it('F40: posts without a body, blocks double clicks and shows the returned Pending signup', async () => {
    signIn('Volunteer');
    await openEvent();
    button('Request shift')?.click();
    harness.detectChanges();
    expect(button('Sending…')?.disabled).toBe(true);
    expect(text()).not.toContain('Awaiting review');
    const request = http.expectOne('/api/shifts/7/signup');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toBeNull();
    request.flush(signup(), { status: 201, statusText: 'Created' });
    http
      .expectOne('/api/events/42')
      .flush(testEvent({ shifts: [testShift({ approvedSignups: 4, placesLeft: 1 })] }));
    flushMine([testMyShift()]);
    harness.detectChanges();
    expect(text()).toContain('Awaiting review');
    expect(text()).toContain('Request #11');
    expect(text()).toContain('1 of 5 places left');
  });

  it.each([
    [409, 'Shift 7 is already full.'],
    [409, 'You already have an approved sign-up for an overlapping shift.'],
    [400, 'Cannot sign up for a shift that has already started.'],
    [400, "Sign-ups are only allowed for Published events. Current event status: 'Cancelled'."],
  ])('F41: shows the backend %i message inline: %s', async (status, message) => {
    signIn('Volunteer');
    await openEvent();
    button('Request shift')?.click();
    http.expectOne('/api/shifts/7/signup').flush(...failure(status, message));
    flushMine();
    harness.detectChanges();
    expect(root().querySelector('app-shift-choice [role="alert"]')?.textContent).toContain(message);
    expect(text()).not.toContain('Awaiting review');
    expect(button('Request shift')?.disabled).toBe(false);

    button('Refresh places')?.click();
    http.expectOne('/api/events/42').flush(testEvent({ shifts: [testShift({ placesLeft: 0 })] }));
    flushMine();
    harness.detectChanges();
    expect(root().querySelector('app-shift-choice [role="alert"]')).toBeNull();
    expect(text()).toContain('All places are filled.');
  });

  it('F41: a duplicate refusal shows the message and then the real status from the API', async () => {
    signIn('Volunteer');
    await openEvent();
    button('Request shift')?.click();
    const message = 'User 7 has already signed up for shift 7.';
    http.expectOne('/api/shifts/7/signup').flush(...failure(409, message));
    flushMine([testMyShift({ status: 'Cancelled' })]);
    harness.detectChanges();
    const alert = root().querySelector('app-shift-choice [role="alert"]')?.textContent;
    expect(alert).toContain(message);
    expect(alert).toContain('You can request each shift once');
    expect(root().querySelector('app-shift-choice .status-Cancelled')).toBeTruthy();
    expect(button('Request shift')).toBeUndefined();
    expect(button('Cancel request')).toBeUndefined();
  });

  it.each([
    ['Pending', true],
    ['Approved', true],
    ['Rejected', false],
    ['Cancelled', false],
    ['Attended', false],
    ['NoShow', false],
  ] as const)('F43: after a page refresh a %s signup is shown and not offered again', async (status, cancellable) => {
    signIn('Volunteer');
    await openEvent(undefined, [testMyShift({ status, decisionReason: status === 'Rejected' ? 'Team is complete' : null })]);
    expect(root().querySelector(`app-shift-choice .status-${status}`)).toBeTruthy();
    expect(button('Request shift')).toBeUndefined();
    expect(button('Cancel request') !== undefined).toBe(cancellable);
    expect(text().includes('Reason: Team is complete')).toBe(status === 'Rejected');
  });

  it('F43: offers no request until earlier signups are known, and can check again', async () => {
    signIn('Volunteer');
    await harness.navigateByUrl('/events/42');
    http.expectOne('/api/events/42').flush(testEvent({ shifts: [testShift()] }));
    harness.detectChanges();
    expect(text()).toContain('Checking your requests');
    expect(button('Request shift')).toBeUndefined();

    http.expectOne('/api/me/shifts').flush(...failure(500, 'An unexpected error occurred.'));
    harness.detectChanges();
    expect(text()).toContain('Your earlier requests could not be checked.');
    expect(button('Request shift')).toBeUndefined();

    button('Check again')?.click();
    flushMine([testMyShift({ shiftId: 99 }), testMyShift({ userId: 8 })]);
    harness.detectChanges();
    // Another shift's signup, or another user's, does not count for this one.
    expect(button('Request shift')).toBeTruthy();
  });

  it('F42: a cancelled request shows the returned status and is not offered again', async () => {
    await requestShift();
    button('Cancel request')?.click();
    harness.detectChanges();
    expect(root().querySelector('app-confirm-dialog')?.textContent).toContain('24 hours');
    button('Cancel request', 'app-confirm-dialog')?.click();
    http.expectOne('/api/signups/11/cancel').flush(signup('Cancelled'));
    http.expectOne('/api/events/42').flush(testEvent({ shifts: [testShift()] }));
    flushMine([testMyShift({ status: 'Cancelled' })]);
    harness.detectChanges();
    expect(root().querySelector('app-shift-choice .status-Cancelled')).toBeTruthy();
    expect(text()).toContain('A cancelled request cannot be sent again for the same shift.');
    expect(button('Request shift')).toBeUndefined();
    expect(button('Cancel request')).toBeUndefined();
  });

  it('F42: asks for confirmation and keeps the status when the backend refuses', async () => {
    await requestShift();
    button('Cancel request')?.click();
    harness.detectChanges();
    http.expectNone('/api/signups/11/cancel');
    button('Cancel request', 'app-confirm-dialog')?.click();
    const message = 'Sign-ups can only be cancelled up to 24 hours before the shift starts.';
    http.expectOne('/api/signups/11/cancel').flush(...failure(400, message));
    flushMine([testMyShift()]);
    harness.detectChanges();
    expect(root().querySelector('app-shift-choice [role="alert"]')?.textContent).toContain(message);
    expect(text()).toContain('Your request was not cancelled.');
    expect(text()).toContain('Awaiting review');
  });

  it('F42 / F43: cancels from My shifts with shiftSignupId and shows the returned status', async () => {
    await openMyShifts([testMyShift({ shiftSignupId: 501, shiftId: 7 })]);
    openShift();
    confirmCancel();
    harness.detectChanges();
    expect(button('Cancelling…')?.disabled).toBe(true);
    const request = http.expectOne('/api/signups/501/cancel');
    expect(request.request.method).toBe('POST');
    request.flush({ ...signup('Cancelled'), id: 501 });
    harness.detectChanges();
    expect(root().querySelector('.status-Cancelled')).toBeTruthy();
    expect(button('Cancel request')).toBeUndefined();
    flushMine([testMyShift({ shiftSignupId: 501, status: 'Cancelled' })]);
    harness.detectChanges();
    expect(root().querySelectorAll('.shift').length).toBe(1);
    expect(root().querySelector('.status-Cancelled')).toBeTruthy();
  });

  it.each([
    [403, 'You can only cancel your own shift sign-up.'],
    [400, 'Sign-ups can only be cancelled up to 24 hours before the shift starts.'],
  ])('F42: shows the backend %i cancellation error in My shifts and keeps the status', async (status, message) => {
    await openMyShifts([testMyShift()]);
    openShift();
    confirmCancel();
    http.expectOne('/api/signups/11/cancel').flush(...failure(status, message));
    flushMine([testMyShift()]);
    harness.detectChanges();
    expect(root().querySelector('app-confirm-dialog-shell [role="alert"]')?.textContent).toContain(message);
    expect(root().querySelector('.status-Pending')).toBeTruthy();
  });

  it('F42: a refused cancellation shows the status a coordinator set meanwhile', async () => {
    await openMyShifts([testMyShift()]);
    openShift();
    confirmCancel();
    http
      .expectOne('/api/signups/11/cancel')
      .flush(...failure(400, 'Only pending or approved sign-ups can be cancelled. Current status: Rejected.'));
    flushMine([testMyShift({ status: 'Rejected', decisionReason: 'Team is complete' })]);
    harness.detectChanges();
    expect(root().querySelector('.status-Rejected')).toBeTruthy();
    expect(dialog().textContent).toContain('Team is complete');
    expect(button('Cancel request')).toBeUndefined();
  });

  it('F42 / F43: only future Pending and Approved signups can be cancelled', () => {
    const now = Date.parse('2099-03-01T08:00:00Z');
    const later = '2099-03-01T08:00:01Z';
    const cancellable = (['Pending', 'Approved', 'Rejected', 'Cancelled', 'Attended', 'NoShow'] as const).filter(
      (status) => isCancellable(status, later, now),
    );
    expect(cancellable).toEqual(['Pending', 'Approved']);
    expect(isCancellable('Approved', '2099-03-01T08:00:00Z', now)).toBe(false);
  });

  it('F43: shows loading, then every status with its real details', async () => {
    signIn('Volunteer');
    await harness.navigateByUrl('/dashboard/my-shifts');
    harness.detectChanges();
    expect(root().querySelector('app-skeleton-list')).toBeTruthy();
    const request = http.expectOne('/api/me/shifts');
    expect(request.request.headers.get('Authorization')).toBe(`Bearer ${testToken('Volunteer')}`);
    const statuses = ['Pending', 'Approved', 'Rejected', 'Cancelled', 'Attended', 'NoShow'] as const;
    request.flush(statuses.map((status, index) => testMyShift({ shiftSignupId: index + 1, shiftId: index + 1, status })));
    harness.detectChanges();
    expect(root().querySelector('app-skeleton-list')).toBeNull();
    expect(root().querySelectorAll('.shift').length).toBe(6);
    for (const status of statuses) expect(root().querySelector(`.shift .status-${status}`)).toBeTruthy();
    expect(root().querySelector('.status-NoShow')?.textContent?.trim()).toBe('No show');
    openShift();
    expect(dialog().querySelector('dl a')?.getAttribute('href')).toBe('/events/42');
    for (const value of ['Spring clean-up', 'Morning crew', 'City park, Amman', '3 of 5 places left', 'Dec 1, 2026']) {
      expect(dialog().textContent).toContain(value);
    }
    button('Close')?.click();
    harness.detectChanges();
    expect(dialog()).toBeNull();
  });

  it('F43: shows an empty state without inventing rows, and an error that can be retried', async () => {
    await openMyShifts([]);
    expect(root().querySelector('app-empty-state')?.textContent).toContain('No shift requests yet');
    expect(root().querySelector('.shift')).toBeNull();

    await harness.navigateByUrl('/about');
    await harness.navigateByUrl('/dashboard/my-shifts');
    http.expectOne('/api/me/shifts').flush(...failure(500, 'An unexpected error occurred.'));
    harness.detectChanges();
    expect(root().querySelector('app-empty-state')?.textContent).toContain('An unexpected error occurred.');
    button('Try again')?.click();
    flushMine([testMyShift()]);
    harness.detectChanges();
    expect(root().querySelectorAll('.shift').length).toBe(1);
  });

  it('F43: opens on the month of the next shift, and filters by week or period from the URL', async () => {
    const local = (day: number, hour: number) => new Date(2099, 2, day, hour).toISOString();
    await openMyShifts([
      testMyShift({ shiftStartTime: local(11, 9), shiftEndTime: local(11, 13) }),
      testMyShift({ shiftSignupId: 12, shiftTitle: 'Later crew', shiftStartTime: local(18, 15), shiftEndTime: local(18, 17) }),
    ]);
    const heading = () => root().querySelector('#calendar-heading')?.textContent?.replace(/\s+/g, ' ').trim();
    const titles = () => [...root().querySelectorAll('.days .shift b')].map((item) => item.textContent);
    const set = (selector: string, value: string) => {
      const control = root().querySelector(selector) as HTMLInputElement;
      control.value = value;
      control.dispatchEvent(new Event('change'));
    };
    expect(heading()).toBe('March 2099 2 shifts');
    expect(root().querySelectorAll('.days > li').length).toBe(35);
    expect(titles()).toEqual(['Morning crew', 'Later crew']);

    set('#ms-view', 'week');
    await vi.waitFor(() => expect(router.url).toContain('view=week&date=2099-03-11'));
    harness.detectChanges();
    expect(heading()).toBe('Mar 8 – Mar 14, 2099 1 shift');
    set('#ms-date', '2099-03-20');
    await vi.waitFor(() => expect(router.url).toContain('date=2099-03-20'));
    harness.detectChanges();
    expect(titles()).toEqual(['Later crew']);
    root().querySelector<HTMLElement>('[aria-label="Next week"]')?.click();
    await vi.waitFor(() => expect(router.url).toContain('date=2099-03-27'));
    harness.detectChanges();
    expect(text()).toContain('No shifts in this week.');

    set('#ms-view', 'period');
    await vi.waitFor(() => expect(router.url).toContain('from=2099-03-22&to=2099-03-28'));
    harness.detectChanges();
    set('#ms-from', '2099-03-11');
    await vi.waitFor(() => expect(router.url).toContain('from=2099-03-11'));
    harness.detectChanges();
    expect(titles()).toEqual(['Morning crew', 'Later crew']);
    set('#ms-to', '2099-03-17');
    await vi.waitFor(() => expect(router.url).toContain('to=2099-03-17'));
    harness.detectChanges();
    // March 18 completes the last week but is outside the period.
    expect(titles()).toEqual(['Morning crew']);
    set('#ms-to', '2099-03-01');
    await vi.waitFor(() => expect(router.url).toContain('to=2099-03-01'));
    harness.detectChanges();
    expect(root().querySelector('#ms-error')?.textContent).toContain('must not be before');

    button('Clear filter')?.click();
    await vi.waitFor(() => expect(router.url).toBe('/dashboard/my-shifts'));
    harness.detectChanges();
    expect(heading()).toBe('March 2099 2 shifts');
    // One read serves every filter.
    http.expectNone((req) => req.url === '/api/me/shifts');
  });

  it('F43: a year typed halfway does not draw centuries of weeks', async () => {
    await openMyShifts([testMyShift()], '/dashboard/my-shifts?view=period&from=0002-01-01&to=2099-12-31');
    expect(root().querySelectorAll('.days > li').length).toBe(7);
    expect(root().querySelectorAll('.shift').length).toBe(1);
  });

  it('F36: names the coordinator when the API sends one', async () => {
    await openEvent(testEvent({ coordinatorName: 'Mona Saleh' }));
    expect(root().querySelector('.event-summary')?.textContent).toContain('Mona Saleh');
    await harness.navigateByUrl('/about');
    await openEvent(testEvent());
    expect(root().querySelector('.event-summary')?.textContent).not.toContain('Coordinator');
  });

  it('F43: a 401 ends the session, and staff never reach the Volunteer endpoint', async () => {
    signIn('Volunteer');
    await harness.navigateByUrl('/dashboard/my-shifts');
    http.expectOne('/api/me/shifts').flush(...failure(401, 'Authentication is required.'));
    expect(session.isAuthenticated()).toBe(false);

    await harness.navigateByUrl('/about');
    signIn('Admin');
    await harness.navigateByUrl('/dashboard/my-shifts');
    expect(router.url).toContain('/access-denied');
  });

  it('F43: shows backend totals and attended history', async () => {
    signIn('Volunteer');
    await harness.navigateByUrl('/dashboard/history');
    http.expectOne('/api/volunteers/me/history').flush({
      totalCreditedHours: 12.5,
      attendedShiftsCount: 1,
      attendedShifts: [
        {
          shiftSignupId: 11,
          shiftId: 7,
          shiftTitle: 'Morning crew',
          eventId: 42,
          eventTitle: 'Spring clean-up',
          shiftStartTime: '2026-03-01T08:00:00Z',
          shiftEndTime: '2026-03-01T12:00:00Z',
          checkInTime: null,
          hoursCredited: 4,
          status: 'Attended',
        },
      ],
    });
    harness.detectChanges();
    expect(root().querySelector('[data-testid="total-hours"]')?.textContent).toBe('12.5');
    expect(root().querySelector('[data-testid="attended-count"]')?.textContent).toBe('1');
    expect(root().querySelectorAll('tbody tr').length).toBe(1);
    expect(root().querySelector('tbody')?.textContent).toContain('Spring clean-up');
  });

  it('F44: parses only complete QR links', () => {
    expect(parseCheckInLink('http://localhost:4200/check-in?shift=7&token=ABC')).toEqual({ shiftId: 7, token: 'ABC' });
    expect(parseCheckInLink('http://localhost:4200/check-in?shift=x&token=ABC')).toBeNull();
    expect(parseCheckInLink('http://localhost:4200/check-in?shift=7')).toBeNull();
    expect(parseCheckInLink('ABC')).toBeNull();
  });

  it('F44: sends an anonymous QR scan to sign in with the link preserved', async () => {
    await harness.navigateByUrl('/check-in?shift=7&token=ABC');
    expect(router.parseUrl(router.url).queryParams['returnUrl']).toBe('/dashboard/check-in?shift=7&token=ABC');
  });

  it('F44: a scanned link checks in at once and hides the token from the URL', async () => {
    signIn('Volunteer');
    await harness.navigateByUrl('/check-in?shift=7&token=ABC');
    await vi.waitFor(() => expect(router.url).toBe('/dashboard/check-in'));
    const request = http.expectOne('/api/shiftqr/7/check-in');
    expect(request.request.body).toEqual({ token: 'ABC' });
    request.flush({
      shiftId: 7,
      signupId: 11,
      checkInTime: '2026-12-26T09:00:00Z',
      hoursCredited: 4,
      message: 'Check-in recorded successfully.',
    });
    harness.detectChanges();
    expect(text()).toContain('Check-in recorded successfully.');
    expect(text()).toContain('4 hours credited');
  });

  it.each([
    [400, 'This code has expired. Scan the screen again.'],
    [400, 'Check-in is closed because this shift has already ended.'],
    [403, 'You do not have an approved signup for this shift.'],
  ])('F44: a refused scan (%i) says why and sends the volunteer to the coordinator: %s', async (status, message) => {
    signIn('Volunteer');
    await harness.navigateByUrl('/dashboard/check-in?shift=7&token=ABC');
    http.expectOne('/api/shiftqr/7/check-in').flush(...failure(status, message));
    harness.detectChanges();
    const alert = root().querySelector('[role="alert"]')?.textContent;
    expect(alert).toContain(message);
    expect(alert).toContain('Go to the coordinator.');
    expect(button('Scan again')).toBeTruthy();
    // One clear answer: no general error message beside it.
    expect(TestBed.inject(ToastService).items()).toEqual([]);
    expect(text()).not.toContain('hours credited');
  });

  it('F44: a second scan is not presented as a failure', async () => {
    signIn('Volunteer');
    await harness.navigateByUrl('/dashboard/check-in?shift=7&token=ABC');
    http.expectOne('/api/shiftqr/7/check-in').flush(...failure(409, 'You have already checked in to this shift.'));
    harness.detectChanges();
    expect(root().querySelector('[role="alert"]')).toBeNull();
    expect(text()).toContain('You were already checked in');
  });

  it.each([
    [new DOMException('', 'NotAllowedError'), 'not allowed to use your camera'],
    [new DOMException('', 'NotFoundError'), 'No camera was found'],
    [null, 'cannot open the camera'],
  ])('F44: without a camera nothing can be typed; the coordinator is the way (%s)', async (error, reason) => {
    const original = Object.getOwnPropertyDescriptor(navigator, 'mediaDevices');
    const mediaDevices = error ? { getUserMedia: () => Promise.reject(error) } : undefined;
    Object.defineProperty(navigator, 'mediaDevices', { value: mediaDevices, configurable: true });
    try {
      signIn('Volunteer');
      await harness.navigateByUrl('/dashboard/check-in');
      expect(root().querySelector('app-check-in input')).toBeNull();
      button('Scan QR code', 'app-check-in')?.click();
      await vi.waitFor(() => {
        harness.detectChanges();
        expect(root().querySelector('[role="alert"]')?.textContent).toContain(reason);
      });
      expect(text()).toContain('Go to the coordinator.');
    } finally {
      if (original) Object.defineProperty(navigator, 'mediaDevices', original);
      else Reflect.deleteProperty(navigator, 'mediaDevices');
    }
  });

  it('F44: keeps staff out of the Volunteer page', async () => {
    signIn('Coordinator');
    await harness.navigateByUrl('/check-in?shift=7&token=ABC');
    expect(router.url).toContain('/access-denied');
  });
});
