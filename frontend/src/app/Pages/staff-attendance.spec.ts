import { TestBed } from '@angular/core/testing';
import {
  EventResponseDto,
  EventWithPendingSignupsDto,
  ShiftRosterEntryDto,
  ShiftSignupResponseDto,
  SignupRequestDto,
  VolunteerDetailDto,
} from '../Models';
import { testEvent, testShift } from '../Core/test-events';
import { TestWorkspace } from '../Core/test-workspace';
import { QR_REFRESH_MS } from './attendance/shift-qr.component';

const signup = (overrides: Partial<ShiftSignupResponseDto> = {}): ShiftSignupResponseDto => ({
  id: 11,
  shiftId: 7,
  userId: 20,
  status: 'Pending',
  signedUpAt: '2026-12-01T10:00:00Z',
  decisionReason: null,
  ...overrides,
});

const request = (overrides: Partial<SignupRequestDto> = {}): SignupRequestDto => ({
  signupId: 11,
  status: 'Pending',
  signedUpAt: '2026-12-01T10:00:00Z',
  decisionReason: null,
  volunteerId: 20,
  volunteerName: 'Lina Haddad',
  volunteerEmail: 'lina@example.test',
  volunteerSkills: ['First aid'],
  eventId: 42,
  eventTitle: 'Spring clean-up',
  eventStatus: 'Published',
  shiftId: 7,
  shiftTitle: 'Morning crew',
  shiftStartTime: '2099-03-01T08:00:00Z',
  shiftEndTime: '2099-03-01T12:00:00Z',
  capacity: 5,
  placesLeft: 3,
  ...overrides,
});
const volunteer = (overrides: Partial<VolunteerDetailDto> = {}): VolunteerDetailDto => ({
  userId: 20,
  fullName: 'Lina Haddad',
  email: 'lina@example.test',
  phoneNumber: null,
  photoUrl: null,
  isActive: true,
  createdAt: '2026-01-01T00:00:00Z',
  city: 'Amman',
  dateOfBirth: null,
  bio: null,
  totalHours: 4,
  skills: [{ id: 3, name: 'First aid' }],
  ...overrides,
});
const WAITING: EventWithPendingSignupsDto = {
  eventId: 42,
  eventTitle: 'Spring clean-up',
  eventStartDate: '2099-03-01T08:00:00Z',
  pendingSignups: 2,
};

const entry = (overrides: Partial<ShiftRosterEntryDto> = {}): ShiftRosterEntryDto => ({
  signupId: 11,
  volunteerId: 20,
  fullName: 'Lina Haddad',
  status: 'Approved',
  signedUpAt: '2026-12-01T10:00:00Z',
  checkInTime: null,
  hoursCredited: 0,
  shiftId: 7,
  shiftTitle: 'Morning crew',
  shiftStartTime: '2099-03-01T08:00:00Z',
  shiftEndTime: '2099-03-01T12:00:00Z',
  ...overrides,
});
const ATTENDED = entry({
  status: 'Attended',
  checkInTime: '2099-03-01T08:05:00Z',
  hoursCredited: 4,
});
const ROSTER = '/api/shifts/7/roster';

describe('F51 / F52 sign-up queue', () => {
  let ws: TestWorkspace;
  afterEach(() => ws.close());

  const URL_ = '/dashboard/coordinator/signups';
  const events = (items: EventWithPendingSignupsDto[]) =>
    ws.reply('GET', '/api/signups/pending-events', items);
  const requests = (items: SignupRequestDto[], page = 1, total = items.length) =>
    ws.reply('GET', '/api/signups', { items, page, pageSize: 20, total });
  const openEvent = async () => {
    ws = await TestWorkspace.open('Coordinator', `${URL_}?eventId=42`);
    events([WAITING]);
    requests([request()]);
  };

  it('lists only the events that wait for a decision, then the requests of one', async () => {
    ws = await TestWorkspace.open('Coordinator', URL_);
    ws.http.expectNone('/api/events');
    ws.http.expectNone('/api/signups');
    events([WAITING]);
    const link = ws.page.querySelector<HTMLElement>('a.event')!;
    expect(link.textContent).toContain('Spring clean-up');
    expect(link.textContent).toContain('2 waiting');
    link.click();
    await ws.settle();
    const sent = requests([request()]);
    expect(sent.params.toString()).toBe('eventId=42&status=Pending&page=1&pageSize=20');
    const card = ws.page.querySelector('article')?.textContent;
    for (const value of ['Lina Haddad', 'First aid', 'Morning crew', '3 of 5 places left', 'Awaiting review']) {
      expect(card).toContain(value);
    }
  });

  it('says so when nothing waits', async () => {
    ws = await TestWorkspace.open('Admin', URL_);
    events([]);
    expect(ws.page.textContent).toContain('No new requests');
  });

  it('shows all requests with their events, and decides only pending ones of published events', async () => {
    ws = await TestWorkspace.open('Admin', URL_);
    events([WAITING]);
    ws.click('Show all requests');
    await ws.settle();
    const sent = requests(
      [
        request(),
        request({ signupId: 12, volunteerName: 'Omar', status: 'Rejected', decisionReason: 'Full' }),
        request({ signupId: 13, volunteerName: 'Sara', eventStatus: 'Completed' }),
      ],
      1,
      23,
    );
    expect(sent.params.has('status')).toBe(false);
    const cards = Array.from(ws.page.querySelectorAll('article'));
    expect(cards.map((card) => card.querySelectorAll('button').length)).toEqual([2, 0, 0]);
    expect(cards[1].textContent).toContain('Spring clean-up');
    expect(cards[1].textContent).toContain('Reason: Full');
    ws.click('Next');
    await ws.settle();
    expect(ws.url).toContain('page=2');
    requests([request({ signupId: 14 })], 2, 21);
  });

  it('approves from the API response and reads the queue again', async () => {
    await openEvent();
    ws.click('Approve Lina Haddad');
    expect(ws.page.querySelector('article app-badge')?.textContent).toContain('Awaiting review');
    ws.reply('POST', '/api/signups/11/approve', signup({ status: 'Approved' }));
    events([]);
    requests([]);
    expect(ws.page.textContent).toContain('No requests waiting');
    expect(ws.page.querySelector('h2')?.textContent).toContain('Spring clean-up');
    expect(ws.page.querySelector('[aria-labelledby="decided-heading"]')?.textContent).toContain(
      'Approved',
    );
  });

  it('rejects with a reason and shows the reason the API stored', async () => {
    await openEvent();
    ws.click('Reject Lina Haddad');
    await ws.enter('#sq-reason', '  The team is full  ');
    ws.confirm();
    const sent = ws.reply(
      'POST',
      '/api/signups/11/reject',
      signup({ status: 'Rejected', decisionReason: 'The team is full' }),
    );
    expect(sent.body).toEqual({ reason: 'The team is full' });
    events([]);
    requests([]);
    expect(ws.page.textContent).toContain('Reason: The team is full');
  });

  it('keeps the request and shows a capacity conflict', async () => {
    await openEvent();
    ws.click('Approve Lina Haddad');
    ws.refuse('POST', '/api/signups/11/approve', 409, 'Shift 7 is already full.');
    events([WAITING]);
    requests([request()]);
    expect(ws.page.querySelector('article')?.textContent).toContain('Shift 7 is already full.');
    expect(ws.page.textContent).not.toContain('Decided just now');
  });

  it('shows the ownership error of an event that belongs to someone else', async () => {
    ws = await TestWorkspace.open('Coordinator', `${URL_}?eventId=42`);
    events([]);
    ws.refuse('GET', '/api/signups', 403, 'You do not own this event.');
    expect(ws.page.textContent).toContain('You do not own this event.');
  });
});

describe('F53–F55 attendance', () => {
  let ws: TestWorkspace;
  const created: string[] = [];
  const revoked: string[] = [];

  beforeEach(() => {
    created.length = revoked.length = 0;
    URL.createObjectURL = () => {
      created.push(`blob:${created.length + 1}`);
      return created[created.length - 1];
    };
    URL.revokeObjectURL = (url) => void revoked.push(url);
  });
  afterEach(() => {
    vi.useRealTimers();
    ws.close();
  });

  const hour = 3_600_000;
  const at = (offset: number) => new Date(Date.now() + offset).toISOString();
  const eventWith = (start: number, end: number, status: EventResponseDto['status'] = 'Published') =>
    testEvent({
      coordinatorId: 7,
      status,
      endDate: at(9 * hour),
      shifts: [testShift({ startTime: at(start), endTime: at(end) })],
    });
  const RUNNING = eventWith(-hour, 3 * hour);

  const open = async (roster = [entry()], event = RUNNING, page = 'qr-code') => {
    ws = await TestWorkspace.open(
      'Coordinator',
      `/dashboard/coordinator/${page}?eventId=42&shiftId=7`,
    );
    ws.replyEvents([event]);
    ws.reply('GET', '/api/events/42', event);
    ws.reply('GET', ROSTER, roster);
  };
  const rows = () =>
    Array.from(ws.page.querySelectorAll('[aria-labelledby="roster-heading"] tbody tr')).map((row) =>
      Array.from(row.querySelectorAll('td')).map((cell) => cell.textContent?.trim()),
    );
  const png = () => new Blob(['png'], { type: 'image/png' });

  it('F53: requests the QR image on demand, replaces it, and stops when hidden', async () => {
    await open();
    ws.http.expectNone('/api/shiftqr/7/qr');
    vi.useFakeTimers();
    ws.click('Show QR code');
    vi.advanceTimersByTime(0);
    const request = ws.reply('GET', '/api/shiftqr/7/qr', png());
    expect(request.cache).toBe('no-store');
    ws.reply('GET', ROSTER, [entry()]);
    expect(ws.page.querySelector('img.qr')?.getAttribute('src')).toBe('blob:1');

    vi.advanceTimersByTime(QR_REFRESH_MS);
    ws.reply('GET', '/api/shiftqr/7/qr', png());
    ws.reply('GET', ROSTER, [entry()]);
    expect(ws.page.querySelector('img.qr')?.getAttribute('src')).toBe('blob:2');
    expect(revoked).toEqual(['blob:1']);

    ws.click('Hide code');
    expect(ws.page.querySelector('img.qr')).toBeNull();
    expect(revoked).toEqual(['blob:1', 'blob:2']);
    vi.advanceTimersByTime(QR_REFRESH_MS * 3);
    ws.http.expectNone('/api/shiftqr/7/qr');
  });

  it('F53: removes the code and stops asking when a refresh fails', async () => {
    await open();
    vi.useFakeTimers();
    ws.click('Show QR code');
    vi.advanceTimersByTime(0);
    ws.reply('GET', '/api/shiftqr/7/qr', png());
    ws.reply('GET', ROSTER, [entry()]);
    vi.advanceTimersByTime(QR_REFRESH_MS);
    ws.refuse('GET', '/api/shiftqr/7/qr', 403, 'Not the owner.');
    expect(ws.page.querySelector('img.qr')).toBeNull();
    expect(ws.page.querySelector('app-shift-qr [role="alert"]')).toBeTruthy();
    vi.advanceTimersByTime(QR_REFRESH_MS * 3);
    ws.http.expectNone('/api/shiftqr/7/qr');
  });

  it('F54 / F55: checks in the roster volunteer and shows what the API stored', async () => {
    await open([
      entry(),
      entry({ signupId: 12, volunteerId: 21, fullName: 'Omar', status: 'Pending' }),
    ]);
    // Staff choose from the roster: no directory search and no typed id.
    ws.http.expectNone('/api/volunteers');
    expect(ws.page.querySelector('input')).toBeNull();
    expect(ws.page.querySelector('.totals')).toBeNull();
    expect(ws.page.querySelector('[aria-label="Check in Omar"]')).toBeNull();
    expect(ws.page.querySelector('[data-testid="waiting"]')?.textContent).toContain('1 approved');

    ws.click('Check in Lina Haddad');
    ws.http.expectNone((request) => request.method === 'POST');
    ws.confirm();
    const request = ws.reply('POST', '/api/shiftqr/7/manual-check-in', {
      shiftId: 7,
      signupId: 11,
      checkInTime: '2099-03-01T08:05:00Z',
      hoursCredited: 4,
      message: 'Check-in recorded successfully.',
    });
    expect(request.body).toEqual({ volunteerId: 20 });
    expect(rows()[0][1]).toBe('Approved');
    ws.reply('GET', ROSTER, [ATTENDED]);
    const [name, status, time, hours] = rows()[0];
    expect([name, status, hours]).toEqual(['Lina Haddad', 'Attended', '4']);
    expect(time).toContain('2099');
    expect(ws.page.querySelector('[aria-label="Check in Lina Haddad"]')).toBeNull();
    expect(ws.page.querySelector('[data-testid="waiting"]')?.textContent).toContain('0 approved');
  });

  it('F54: shows the refusal and reads the roster again', async () => {
    await open();
    ws.click('Check in Lina Haddad');
    ws.confirm();
    ws.refuse(
      'POST',
      '/api/shiftqr/7/manual-check-in',
      409,
      'Volunteer has already checked in to this shift.',
    );
    expect(rows()[0][1]).toBe('Approved');
    ws.reply('GET', ROSTER, [ATTENDED]);
    expect(ws.page.querySelector('tbody [role="alert"]')?.textContent).toContain(
      'Volunteer has already checked in to this shift.',
    );
    expect(rows()[0][1]).toBe('Attended');
  });

  it('F54: shows why a roster is refused and tries again', async () => {
    ws = await TestWorkspace.open(
      'Coordinator',
      '/dashboard/coordinator/attendance?eventId=42&shiftId=7',
    );
    ws.replyEvents([]);
    ws.reply('GET', '/api/events/42', RUNNING);
    ws.refuse('GET', ROSTER, 403, 'You do not own this event.');
    expect(ws.page.textContent).toContain('You do not own this event.');
    expect(rows()).toEqual([]);
    ws.click('Try again');
    ws.reply('GET', ROSTER, []);
    expect(ws.page.textContent).toContain('No one has signed up for this shift.');
  });

  it('F55: the report sums one shift up, without check-in or QR code', async () => {
    await open(
      [ATTENDED, entry({ signupId: 12, status: 'NoShow' }), entry({ signupId: 13 })],
      eventWith(-9 * hour, -5 * hour, 'Completed'),
      'attendance',
    );
    expect(rows().map((row) => [row[1], row[3]])).toEqual([
      ['Attended', '4'],
      ['No show', '0'],
      ['Approved', '0'],
    ]);
    const total = (id: string) => ws.page.querySelector(`[data-testid="${id}"]`)?.textContent;
    expect(['attended', 'no-show', 'waiting', 'hours'].map(total)).toEqual(['1', '1', '1', '4']);
    expect(ws.page.querySelector('app-shift-qr')).toBeNull();
    expect(ws.page.querySelector('tbody button')).toBeNull();
  });

  it('F53: says when the code opens, or that it is closed', async () => {
    await open([], eventWith(2 * hour, 4 * hour));
    expect(ws.page.querySelector('.alert')?.textContent).toContain('opens on');
    expect(ws.page.querySelector('app-shift-qr')).toBeNull();
    ws.close();
    TestBed.resetTestingModule();
    await open([], eventWith(-4 * hour, -hour));
    expect(ws.page.querySelector('.alert')?.textContent).toContain('is closed');
    expect(ws.page.querySelector('.alert a')?.getAttribute('href')).toBe(
      '/dashboard/coordinator/attendance?eventId=42&shiftId=7',
    );
    expect(ws.page.querySelector('app-shift-qr')).toBeNull();
  });

  it('finds an event by name; the QR page lists only events that can still take one', async () => {
    const list = [
      testEvent({ id: 1, title: 'Food bank', endDate: at(hour) }),
      testEvent({ id: 2, title: 'Tree day', endDate: at(hour) }),
      testEvent({ id: 3, title: 'Food fair', endDate: at(-hour) }),
      testEvent({ id: 4, title: 'Food drive', status: 'Completed', endDate: at(-hour) }),
      testEvent({ id: 5, title: 'Food draft', status: 'Draft', endDate: at(hour) }),
    ];
    const titles = () =>
      Array.from(ws.page.querySelectorAll('a.event strong')).map((item) => item.textContent);
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/qr-code');
    // The API leaves out the events of other coordinators.
    expect(ws.replyEvents(list).params.get('mine')).toBe('true');
    // Soonest first: the API sends the latest first.
    expect(titles()).toEqual(['Tree day', 'Food bank']);
    await ws.enter('#at-search', 'food');
    expect(titles()).toEqual(['Food bank']);

    await ws.harness.navigateByUrl('/dashboard/coordinator/attendance');
    ws.replyEvents(list);
    expect(ws.page.querySelector('h1')?.textContent).toBe('Attendance report');
    await ws.enter('#at-search', 'food');
    expect(titles()).toEqual(['Food bank', 'Food fair', 'Food drive']);
    ws.page.querySelector<HTMLElement>('a.event')?.click();
    await ws.settle();
    ws.reply('GET', '/api/events/1', RUNNING);
    await ws.enter('#at-shift', '7');
    ws.reply('GET', ROSTER, []);
    expect(ws.url).toContain('shiftId=7');
  });

  it('F55: offers no action that marks a no-show', async () => {
    await open();
    const actions = Array.from(ws.page.querySelectorAll('button')).map(
      (button) => button.textContent ?? '',
    );
    expect(actions.some((action) => /no.?show/i.test(action))).toBe(false);
  });

  it('F55: the directory shows persisted totals and sends the exact filter names', async () => {
    ws = await TestWorkspace.open(
      'Coordinator',
      '/dashboard/coordinator/volunteers?search=li&city=Amman&skillId=3&page=2',
    );
    ws.reply('GET', '/api/skills', [{ id: 3, name: 'First aid' }]);
    const request = ws.reply('GET', '/api/volunteers', {
      items: [volunteer({ totalHours: 8.5 })],
      page: 2,
      pageSize: 10,
      total: 11,
    });
    expect(request.params.toString()).toBe('search=li&city=Amman&skillId=3&page=2&pageSize=10');
    expect(ws.page.querySelector('tbody')?.textContent).toContain('8.5');
  });
});
