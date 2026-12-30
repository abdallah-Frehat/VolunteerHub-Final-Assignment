import { testEvent, testMyShift, testShift } from '../Core/test-events';
import { TestWorkspace } from '../Core/test-workspace';
import { SignupStatus } from '../Models';

const MINE = { coordinatorId: 7 };
const KPIS = {
  activeVolunteers: 12,
  upcomingEvents: 3,
  hoursThisMonth: 40.5,
  attendanceRate: 87.25,
};
const MONTHS = [
  { month: '2026-07', hours: 0 },
  { month: '2026-08', hours: 5 },
  { month: '2026-09', hours: 20 },
  { month: '2026-10', hours: 0 },
  { month: '2026-11', hours: 7.5 },
  { month: '2026-12', hours: 10 },
];

describe('F45–F47 dashboard', () => {
  let ws: TestWorkspace;
  afterEach(() => ws.close());

  const text = (id: string) => ws.page.querySelector(`[data-testid="${id}"]`)?.textContent;

  for (const [role, scope] of [
    ['Admin', 'across all events'],
    ['Coordinator', 'the events you coordinate'],
  ] as const) {
    it(`F45: shows the API's own KPI values to a ${role}`, async () => {
      ws = await TestWorkspace.open(role, '/dashboard');
      expect(ws.page.textContent).toContain('Loading key figures…');
      ws.reply('GET', '/api/dashboard/kpis', KPIS);
      ws.reply('GET', '/api/dashboard/charts/hours-per-month', MONTHS);
      ws.reply('GET', '/api/dashboard/charts/attendance-per-event', []);
      expect(ws.page.textContent).toContain(scope);
      expect(text('kpi-volunteers')).toBe('12');
      expect(text('kpi-events')).toBe('3');
      expect(text('kpi-hours')).toBe('40.5');
      expect(text('kpi-rate')).toBe('87.25%');
      expect(ws.page.textContent).toContain('No one has signed up for an event yet.');
    });
  }

  it('F45: a Volunteer sees their own figures and next shift, without a dashboard endpoint', async () => {
    const at = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString();
    const shift = (id: number, status: SignupStatus, days: number, eventTitle: string) =>
      testMyShift({
        shiftSignupId: id,
        status,
        eventTitle,
        shiftStartTime: at(days),
        shiftEndTime: at(days + 0.1),
      });
    ws = await TestWorkspace.open('Volunteer', '/dashboard');
    ws.http.expectNone((request) => request.url.startsWith('/api/dashboard'));
    ws.reply('GET', '/api/me/shifts', [
      shift(1, 'Pending', 2, 'Tree planting'),
      shift(2, 'Approved', 5, 'Food bank'),
      shift(3, 'NoShow', -9, 'Old event'),
      shift(4, 'Cancelled', 1, 'Dropped event'),
    ]);
    ws.reply('GET', '/api/volunteers/me/history', {
      totalCreditedHours: 7.5,
      attendedShiftsCount: 3,
      attendedShifts: [{ checkInTime: at(0), shiftStartTime: at(0), hoursCredited: 2.5 }],
    });
    expect(text('my-total-hours')).toBe('7.5');
    expect(text('my-month-hours')).toBe('2.5');
    expect(text('my-rate')).toBe('75%');
    expect(text('my-pending')).toBe('1');
    // The approved shift comes first, although an unanswered request is earlier.
    expect(text('next-when')).toBe('In 5 days');
    expect(ws.page.querySelector('.next-title')?.textContent).toContain('Food bank');
    expect(ws.page.querySelector('app-volunteer-overview ul')?.textContent).toContain('Tree planting');
    expect(ws.page.textContent).not.toContain('Dropped event');
    expect(ws.page.querySelectorAll('.columns li')).toHaveLength(6);
  });

  it('F45: a new Volunteer gets zeros, no invented rate, and a way to find events', async () => {
    ws = await TestWorkspace.open('Volunteer', '/dashboard');
    ws.reply('GET', '/api/me/shifts', []);
    ws.reply('GET', '/api/volunteers/me/history', {
      totalCreditedHours: 0,
      attendedShiftsCount: 0,
      attendedShifts: [],
    });
    expect(text('my-total-hours')).toBe('0');
    expect(text('my-rate')).toBe('–');
    expect(ws.page.textContent).toContain('You have no shift coming up.');
  });

  it('F13: the menu button closes and reopens the sidebar on a wide screen', async () => {
    ws = await TestWorkspace.open('Volunteer', '/dashboard/check-in');
    const shell = ws.root.querySelector('.dashboard-shell') as HTMLElement;
    const toggle = ws.root.querySelector('#sidebarToggle') as HTMLElement;
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    ws.click('Toggle sidebar');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(shell.classList).toContain('sb-sidenav-toggled');
    expect(ws.root.querySelector('.nav-scrim')).toBeNull();
    ws.click('Toggle sidebar');
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(shell.classList).not.toContain('sb-sidenav-toggled');
  });

  it('shows one toast when every part fails for the same reason', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard');
    for (const path of ['kpis', 'charts/hours-per-month', 'charts/attendance-per-event']) {
      ws.refuse('GET', `/api/dashboard/${path}`, 500, 'An unexpected error occurred.');
    }
    expect(ws.toasts).toHaveLength(1);
    expect(ws.page.querySelectorAll('app-empty-state')).toHaveLength(3);
  });

  it('F46 / F47: maps every API row, keeps zero months and lets one failed part be retried', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard');
    ws.refuse('GET', '/api/dashboard/kpis', 500, 'An unexpected error occurred.');
    ws.reply('GET', '/api/dashboard/charts/hours-per-month', MONTHS);
    ws.reply('GET', '/api/dashboard/charts/attendance-per-event', [
      { eventId: 42, title: 'Spring clean-up', totalSignups: 10, attended: 6, noShow: 1 },
      { eventId: 43, title: 'Food bank', totalSignups: 5, attended: 0, noShow: 0 },
    ]);

    const months = Array.from(ws.page.querySelectorAll<HTMLElement>('.columns li'));
    expect(months.map((item) => item.querySelector('.value')?.textContent)).toEqual([
      '0',
      '5',
      '20',
      '0',
      '7.5',
      '10',
    ]);
    expect(months.map((item) => item.querySelector('.month')?.textContent?.slice(0, 3))).toEqual([
      'Jul',
      'Aug',
      'Sep',
      'Oct',
      'Nov',
      'Dec',
    ]);
    expect(months.map((item) => item.querySelector<HTMLElement>('.column')?.style.height)).toEqual([
      '0%',
      '25%',
      '100%',
      '0%',
      '37.5%',
      '50%',
    ]);

    const rows = Array.from(ws.page.querySelectorAll('.attendance tbody tr'));
    expect(
      rows.map((row) => Array.from(row.querySelectorAll('td')).map((cell) => cell.textContent)),
    ).toEqual([
      ['10', '6', '1'],
      ['5', '0', '0'],
    ]);
    expect(rows[0].querySelector<HTMLElement>('.bar .attended')?.style.width).toBe('60%');
    expect(rows[1].querySelector('.bar .attended')).toBeNull();

    expect(ws.page.textContent).toContain('Key figures could not be loaded');
    ws.click('Try again');
    ws.reply('GET', '/api/dashboard/kpis', KPIS);
    expect(text('kpi-volunteers')).toBe('12');
  });
});

describe('F48 / F49 event management', () => {
  let ws: TestWorkspace;
  afterEach(() => ws.close());

  const titles = () =>
    Array.from(ws.page.querySelectorAll('li.panel a.text-link:first-child'))
      .filter((link) => link.textContent?.trim() !== 'Edit')
      .map((link) => link.textContent?.trim());

  it('F48: asks the API for the managed events in every status, one page at a time', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events');
    const first = ws.replyEvents(
      [
        testEvent({ ...MINE, id: 1, title: 'Draft one', status: 'Draft' }),
        testEvent({ ...MINE, id: 2, title: 'Done one', status: 'Completed' }),
        testEvent({ ...MINE, id: 3, title: 'Called off', status: 'Cancelled' }),
      ],
      13,
    );
    // The owner comes from the token, so no coordinator id is ever sent.
    expect(first.params.toString()).toBe(
      'mine=true&page=1&pageSize=10&sortBy=startDate&sortDir=desc',
    );
    expect(titles()).toEqual(['Draft one', 'Done one', 'Called off']);

    ws.click('Next');
    await ws.settle();
    expect(ws.replyEvents([testEvent(MINE)], 13).params.get('page')).toBe('2');

    const options = Array.from(ws.page.querySelectorAll<HTMLOptionElement>('#me-status option'));
    expect(options.map((option) => option.value)).toEqual([
      '',
      'Draft',
      'Published',
      'Completed',
      'Cancelled',
    ]);
    await ws.enter('#me-status', 'Completed');
    const byStatus = ws.replyEvents([testEvent({ ...MINE, status: 'Completed' })]);
    expect([byStatus.params.get('status'), byStatus.params.get('page')]).toEqual([
      'Completed',
      '1',
    ]);
    await ws.enter('#me-search', 'park');
    const both = ws.replyEvents([]);
    expect([both.params.get('status'), both.params.get('search')]).toEqual(['Completed', 'park']);
    expect(ws.url).toContain('status=Completed&search=park');
    expect(ws.page.textContent).toContain('No events match');
  });

  it('F48: goes back a page when the last event of a page is gone', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events?page=2');
    ws.replyEvents([], 10);
    await ws.settle();
    expect(ws.replyEvents([testEvent(MINE)], 10).params.get('page')).toBe('1');
    expect(titles()).toEqual(['Spring clean-up']);
  });

  it('F48: shows why the list could not be loaded and tries again', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events');
    ws.refuse('GET', '/api/events', 403, 'Only coordinators and admins can list managed events.');
    expect(ws.page.textContent).toContain('Only coordinators and admins can list managed events.');
    ws.click('Try again');
    ws.replyEvents([]);
    expect(ws.page.textContent).toContain('No events yet');
  });

  it('an Admin manages the events of every coordinator', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/coordinator/events');
    const request = ws.replyEvents([testEvent({ id: 2, title: 'Someone else’s' })]);
    expect(request.params.get('mine')).toBe('true');
    expect(ws.page.textContent).toContain('Someone else’s');
  });

  it('F49: publishes only after confirmation and reads the list again', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events');
    ws.replyEvents([testEvent({ ...MINE, status: 'Draft' })]);
    ws.click('Publish');
    ws.http.expectNone('/api/events/42/publish');
    ws.confirm();
    ws.reply('POST', '/api/events/42/publish', testEvent({ ...MINE, status: 'Published' }));
    ws.replyEvents([testEvent({ ...MINE, status: 'Published' })]);
    expect(ws.page.querySelector('app-badge')?.textContent).toContain('Published');
    expect(ws.toasts).toContain('“Spring clean-up” is now published.');
  });

  it('F49: keeps the keyboard inside the confirmation and returns it to the button', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events');
    ws.replyEvents([testEvent({ ...MINE, status: 'Draft' })]);
    const opener = Array.from(ws.page.querySelectorAll('button')).find(
      (button) => button.textContent?.trim() === 'Publish',
    )!;
    opener.focus();
    opener.click();
    await ws.settle();
    const buttons = Array.from(
      ws.root.querySelectorAll<HTMLElement>('app-confirm-dialog-shell button'),
    );
    const press = (key: string, shiftKey = false) =>
      document.activeElement?.dispatchEvent(
        new KeyboardEvent('keydown', { key, shiftKey, bubbles: true, cancelable: true }),
      );
    expect(document.activeElement).toBe(buttons[0]);
    press('Tab', true);
    expect(document.activeElement).toBe(buttons.at(-1));
    press('Tab');
    expect(document.activeElement).toBe(buttons[0]);
    press('Escape');
    await ws.settle();
    expect(ws.root.querySelector('app-confirm-dialog-shell')).toBeNull();
    expect(document.activeElement).toBe(opener);
  });

  it('F49: shows why the API refused to publish or delete, without changing the row', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events');
    const draft = testEvent({ ...MINE, status: 'Draft' });
    ws.replyEvents([draft]);
    ws.click('Publish');
    ws.confirm();
    ws.refuse(
      'POST',
      '/api/events/42/publish',
      400,
      'An event must have at least one shift before it can be published.',
    );
    ws.replyEvents([draft]);
    expect(ws.page.querySelector('[role="alert"]')?.textContent).toContain('at least one shift');
    expect(ws.page.querySelector('app-badge')?.textContent).toContain('Draft');

    ws.click('Delete');
    ws.confirm();
    ws.refuse(
      'DELETE',
      '/api/events/42',
      409,
      'This event has sign-ups and cannot be deleted. Cancel the event instead.',
    );
    ws.replyEvents([draft]);
    expect(ws.page.querySelector('[role="alert"]')?.textContent).toContain(
      'Cancel the event instead.',
    );
    expect(ws.page.textContent).toContain('Cancel event');
  });

  it('F49: cancels from the event page and removes a deleted event from view', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42');
    ws.reply('GET', '/api/events/42', testEvent({ ...MINE, shifts: [testShift()] }));
    expect(ws.page.textContent).toContain('3 of 5');
    expect(ws.page.textContent).toContain('2 approved, not checked in');
    ws.click('Cancel event');
    ws.confirm();
    ws.reply(
      'POST',
      '/api/events/42/cancel',
      testEvent({ ...MINE, status: 'Cancelled', shifts: [testShift()] }),
    );
    expect(ws.page.querySelector('app-badge')?.textContent).toContain('Cancelled');
    expect(ws.page.textContent).not.toContain('Add shift');

    ws.click('Delete');
    ws.confirm();
    ws.reply('DELETE', '/api/events/42', null);
    await ws.settle();
    expect(ws.url).toBe('/dashboard/coordinator/events');
    ws.replyEvents([]);
  });

  it('shows the places left of the API when attended volunteers fill the shift', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42');
    const shifts = [testShift({ capacity: 5, approvedSignups: 0, placesLeft: 0 })];
    ws.reply('GET', '/api/events/42', testEvent({ ...MINE, shifts }));
    expect(ws.page.querySelector('tbody')?.textContent).toContain('0 of 5');
  });

  it('offers no actions on an event of another coordinator', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42');
    ws.reply('GET', '/api/events/42', testEvent());
    expect(ws.page.textContent).toContain('Another coordinator manages this event');
    expect(ws.page.querySelector('app-event-actions')).toBeNull();
  });

  const fillEvent = async () => {
    await ws.enter('#ev-title', 'Garden day');
    await ws.enter('#ev-desc', 'Plant trees');
    await ws.enter('#ev-city', 'Amman');
    await ws.enter('#ev-location', 'City park');
    await ws.enter('#ev-start', '2099-03-01T10:00');
    await ws.enter('#ev-end', '2099-03-01T14:00');
  };

  it('F48: creates a draft without sending a status, then opens the event', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/new');
    ws.reply('GET', '/api/skills', [{ id: 3, name: 'First aid' }]);
    await fillEvent();
    ws.click('Save draft');
    ws.http.expectNone((request) => request.method === 'POST');
    expect(ws.page.textContent).toContain('Select at least one required skill.');

    ws.click('First aid');
    ws.click('Save draft');
    const request = ws.reply(
      'POST',
      '/api/events',
      testEvent({ ...MINE, id: 50, status: 'Draft' }),
    );
    expect(request.body).toEqual({
      title: 'Garden day',
      description: 'Plant trees',
      location: 'City park',
      city: 'Amman',
      startDate: new Date('2099-03-01T10:00').toISOString(),
      endDate: new Date('2099-03-01T14:00').toISOString(),
      coverImageUrl: null,
      groupLink: null,
      requiredSkillIds: [3],
    });
    await ws.settle();
    expect(ws.url).toBe('/dashboard/coordinator/events/50');
    ws.reply('GET', '/api/events/50', testEvent({ ...MINE, id: 50, status: 'Draft' }));
  });

  describe('cover image', () => {
    const SKILL = { id: 3, name: 'First aid' };
    const stored = testEvent({ ...MINE, requiredSkills: [SKILL], coverImageUrl: '/images/old.png' });
    const preview = () => ws.page.querySelector('.preview img')?.getAttribute('src');
    const choose = (file: File) => {
      const input = ws.page.querySelector<HTMLInputElement>('#ev-cover-file')!;
      Object.defineProperty(input, 'files', { configurable: true, value: [file] });
      input.dispatchEvent(new Event('change'));
      ws.harness.detectChanges();
    };
    beforeEach(async () => {
      URL.createObjectURL = () => 'blob:cover';
      URL.revokeObjectURL = () => undefined;
      ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42/edit');
      ws.reply('GET', '/api/skills', [SKILL]);
      ws.reply('GET', '/api/events/42', stored);
    });

    it('uploads a chosen file with the save, once, and stores its address', async () => {
      expect(preview()).toBe('/images/old.png');
      choose(new File(['image'], 'park.png'));
      expect(preview()).toBe('blob:cover');
      ws.http.expectNone('/api/events/cover-image');

      ws.click('Save changes');
      const upload = ws.reply('POST', '/api/events/cover-image', { imageUrl: '/images/new.png' });
      expect((upload.body as FormData).get('file')).toBeInstanceOf(File);
      const refused = ws.refuse('PUT', '/api/events/42', 409, 'Try again.');
      expect(refused.body.coverImageUrl).toBe('/images/new.png');

      ws.click('Save changes');
      ws.http.expectNone('/api/events/cover-image');
      const saved = testEvent({ ...MINE, coverImageUrl: '/images/new.png' });
      expect(ws.reply('PUT', '/api/events/42', saved).body.coverImageUrl).toBe('/images/new.png');
      await ws.settle();
      ws.reply('GET', '/api/events/42', saved);
      // The managed event shows the picture as volunteers see it.
      expect(ws.page.querySelector('app-cover-image img')?.getAttribute('src')).toBe('/images/new.png');
    });

    it('takes an address instead, refuses a wrong file, and can remove the image', async () => {
      choose(new File(['text'], 'notes.txt'));
      expect(ws.page.querySelector('#ev-cover-error')?.textContent).toContain('JPG, PNG, GIF or WebP');
      expect(preview()).toBe('/images/old.png');
      choose(new File(['image'], 'park.png'));
      await ws.enter('#ev-cover', 'https://img.example/a.jpg');
      expect(preview()).toBe('https://img.example/a.jpg');
      ws.page.querySelector('.preview img')?.dispatchEvent(new Event('error'));
      ws.harness.detectChanges();
      expect(ws.page.querySelector('.preview')?.textContent).toContain('could not be loaded');
      ws.click('Remove image');
      expect(ws.page.querySelector('.preview')?.textContent).toContain('No image yet');
      ws.click('Save changes');
      expect(ws.refuse('PUT', '/api/events/42', 409, 'No.').body.coverImageUrl).toBeNull();
    });
  });

  it('saves a group link only when it is a web address, and shows it on the managed event', async () => {
    const SKILL = { id: 3, name: 'First aid' };
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42/edit');
    ws.reply('GET', '/api/skills', [SKILL]);
    ws.reply('GET', '/api/events/42', testEvent({ ...MINE, requiredSkills: [SKILL] }));
    const type = (value: string) => {
      const input = ws.page.querySelector<HTMLInputElement>('#ev-group')!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    for (const wrong of ['javascript:alert(1)', 'chat.whatsapp.com/abc']) {
      type(wrong);
      ws.click('Save changes');
      expect(ws.page.textContent).toContain('Enter the full link, starting with https://');
      ws.http.expectNone({ method: 'PUT' });
    }
    type(' https://t.me/team ');
    ws.click('Save changes');
    const saved = testEvent({ ...MINE, groupLink: 'https://t.me/team' });
    expect(ws.reply('PUT', '/api/events/42', saved).body.groupLink).toBe('https://t.me/team');
    await ws.settle();
    ws.reply('GET', '/api/events/42', saved);
    expect(ws.page.querySelector('a[href="https://t.me/team"]')).toBeTruthy();
  });

  it('F48: edits with PUT, and keeps the form with the backend message on a refusal', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42/edit');
    ws.reply('GET', '/api/skills', [{ id: 3, name: 'First aid' }]);
    ws.reply(
      'GET',
      '/api/events/42',
      testEvent({ requiredSkills: [{ id: 3, name: 'First aid' }] }),
    );
    await ws.enter('#ev-title', 'New name');
    ws.click('Save changes');
    const request = ws.refuse('PUT', '/api/events/42', 403, 'You are not the owner of this event.');
    expect(request.body.title).toBe('New name');
    expect(ws.page.querySelector('[role="alert"]')?.textContent).toContain(
      'You are not the owner of this event.',
    );
    expect(ws.page.querySelector<HTMLInputElement>('#ev-title')?.value).toBe('New name');
  });

  it('F48: never shows an empty edit form when the event did not load or is closed', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42/edit');
    ws.http.expectOne('/api/skills');
    ws.refuse('GET', '/api/events/42', 404, 'Event with ID 42 was not found.');
    expect(ws.page.querySelector('form')).toBeNull();
    expect(ws.page.textContent).toContain('Event with ID 42 was not found.');
    ws.click('Try again');
    ws.reply('GET', '/api/skills', []);
    ws.reply('GET', '/api/events/42', testEvent({ status: 'Completed' }));
    expect(ws.page.querySelector('form')).toBeNull();
    expect(ws.page.textContent).toContain('can no longer be edited');
  });
});

describe('F50 shift form', () => {
  let ws: TestWorkspace;
  afterEach(() => ws.close());

  it('adds a shift without a title and refuses times outside the event', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42/shifts/new');
    const event = testEvent({
      ...MINE,
      startDate: '2099-03-01T10:00',
      endDate: '2099-03-01T18:00',
    });
    ws.reply('GET', '/api/events/42', event);
    await ws.enter('#sh-capacity', '4');
    await ws.enter('#sh-start', '2099-03-01T09:00');
    await ws.enter('#sh-end', '2099-03-01T12:00');
    ws.click('Create shift');
    expect(ws.page.querySelector('[role="alert"]')?.textContent).toContain(
      'within the event dates',
    );

    await ws.enter('#sh-start', '2099-03-01T10:00');
    ws.click('Create shift');
    const request = ws.reply('POST', '/api/events/42/shifts', testShift());
    expect(request.body).toEqual({
      startTime: new Date('2099-03-01T10:00').toISOString(),
      endTime: new Date('2099-03-01T12:00').toISOString(),
      capacity: 4,
      title: null,
    });
    await ws.settle();
    ws.reply('GET', '/api/events/42', event);
  });

  it('keeps the seconds of times that were not changed, also at the edge of the event', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/42/shifts/7/edit');
    const [startTime, endTime] = ['2099-03-01T08:00:22.000Z', '2099-03-01T12:00:40.000Z'];
    const event = testEvent({
      ...MINE,
      startDate: startTime,
      endDate: endTime,
      shifts: [testShift({ startTime, endTime })],
    });
    ws.reply('GET', '/api/events/42', event);
    await ws.enter('#sh-capacity', '9');
    ws.click('Save shift');
    const { body } = ws.reply('PUT', '/api/shifts/7', testShift());
    expect(body).toMatchObject({ startTime, endTime, capacity: 9 });
    await ws.settle();
    ws.reply('GET', '/api/events/42', event);
  });

  it('shows the refusal when capacity falls below the approved volunteers', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/coordinator/events/42/shifts/7/edit');
    ws.reply('GET', '/api/events/42', testEvent({ shifts: [testShift()] }));
    expect(ws.page.textContent).toContain('3 of 5 places left');
    await ws.enter('#sh-capacity', '1');
    ws.click('Save shift');
    const message =
      'Capacity cannot be reduced below the 2 approved or attended volunteer(s) for a published event.';
    expect(ws.refuse('PUT', '/api/shifts/7', 400, message).body.capacity).toBe(1);
    expect(ws.page.querySelector('[role="alert"]')?.textContent).toContain(message);
  });
});
