import { NotificationResponseDto, VolunteerProfileResponseDto } from '../Models';
import { TestWorkspace } from '../Core/test-workspace';

describe('F60 notifications', () => {
  let ws: TestWorkspace;
  afterEach(() => ws.close());

  const item = (overrides: Partial<NotificationResponseDto> = {}): NotificationResponseDto => ({
    id: 5,
    title: 'Sign-up approved',
    message: 'Your sign-up was approved.',
    link: '/events/42',
    isRead: false,
    createdAt: '2026-12-01T10:00:00Z',
    ...overrides,
  });
  const page = (items: NotificationResponseDto[], total = items.length) => ({
    items,
    page: 1,
    pageSize: 10,
    total,
  });
  const badge = () =>
    ws.root.querySelector('app-dashboard-header .unread-count')?.textContent ?? '';

  it('shows the API count as a badge and reads both again after marking one', async () => {
    ws = await TestWorkspace.open('Volunteer', '/dashboard/check-in');
    expect(badge()).toBe('');
    ws.reply('GET', '/api/notifications/unread-count', { count: 2 });
    ws.http.expectNone('/api/notifications');
    ws.click('Notifications, 2 unread');
    ws.reply('GET', '/api/notifications', page([item(), item({ id: 6 })]));
    ws.reply('GET', '/api/notifications/unread-count', { count: 2 });
    expect(ws.root.querySelector('#notification-list')?.textContent).toContain('Your sign-up was approved.');
    expect(badge()).toBe('2');
    ws.click('Mark as read');
    ws.reply('PATCH', '/api/notifications/5/read', null);
    ws.reply('GET', '/api/notifications', page([item({ isRead: true }), item({ id: 6 })]));
    ws.reply('GET', '/api/notifications/unread-count', { count: 1 });
    expect(badge()).toBe('1');
    expect(ws.root.querySelectorAll('#notification-list .unread')).toHaveLength(1);
  });

  it('marks all as read, pages, and handles a missing notification', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/coordinator/events/new');
    ws.reply('GET', '/api/skills', []);
    ws.reply('GET', '/api/notifications/unread-count', { count: 1 });
    ws.click('Notifications, 1 unread');
    ws.reply('GET', '/api/notifications/unread-count', { count: 1 });
    ws.reply('GET', '/api/notifications', page([item()], 11));
    ws.click('Mark as read');
    ws.refuse('PATCH', '/api/notifications/5/read', 404, 'Notification 5 was not found.');
    ws.reply('GET', '/api/notifications', page([item()], 11));
    ws.reply('GET', '/api/notifications/unread-count', { count: 1 });
    expect(ws.root.querySelector('#notification-list [role="alert"]')?.textContent).toContain(
      'Notification 5 was not found.',
    );

    ws.click('Mark all as read');
    ws.reply('PATCH', '/api/notifications/read-all', { updatedCount: 1 });
    ws.reply('GET', '/api/notifications', page([item({ isRead: true })], 11));
    ws.reply('GET', '/api/notifications/unread-count', { count: 0 });
    expect(badge()).toBe('');

    ws.click('Next');
    await ws.settle();
    expect(ws.reply('GET', '/api/notifications', page([], 11)).params.get('page')).toBe('2');
    // Only the page number changed, so the badge is not requested again.
    ws.http.expectNone('/api/notifications/unread-count');
  });

  it('follows only links inside the application, and shows a failed list', async () => {
    ws = await TestWorkspace.open('Volunteer', '/dashboard/check-in');
    ws.click('Notifications');
    ws.refuse('GET', '/api/notifications', 500, 'An unexpected error occurred.');
    ws.click('Try again');
    ws.reply(
      'GET',
      '/api/notifications',
      page([
        item({ link: 'https://example.test' }),
        item({ id: 6, link: '//example.test' }),
        item({ id: 7 }),
      ]),
    );
    expect(
      Array.from(ws.root.querySelectorAll('#notification-list li a')).map((link) => link.getAttribute('href')),
    ).toEqual(['/events/42']);

    ws.click('Close notifications');
    expect(ws.root.querySelector('#notification-list')).toBeNull();
  });
});

describe('F61 profile', () => {
  let ws: TestWorkspace;
  beforeEach(() => {
    URL.createObjectURL = () => 'blob:photo';
    URL.revokeObjectURL = () => undefined;
  });
  afterEach(() => ws.close());

  const profile = (
    overrides: Partial<VolunteerProfileResponseDto> = {},
  ): VolunteerProfileResponseDto => ({
    id: 1,
    city: 'Amman',
    dateOfBirth: null,
    bio: null,
    totalHours: 8.5,
    photoUrl: null,
    skills: [{ id: 3, name: 'First aid' }],
    ...overrides,
  });
  const PROFILE = '/api/volunteers/me/profile';

  const choose = (file: File) => {
    const input = ws.page.querySelector<HTMLInputElement>('#pr-photo')!;
    Object.defineProperty(input, 'files', { configurable: true, value: [file] });
    input.dispatchEvent(new Event('change'));
    ws.harness.detectChanges();
  };

  const button = (label: string) =>
    Array.from(ws.page.querySelectorAll('button')).find((item) => item.textContent?.trim() === label);
  const SKILLS = [
    { id: 3, name: 'First aid' },
    { id: 4, name: 'Cooking' },
  ];

  it('shows the stored data first, and edits it only after Edit profile', async () => {
    ws = await TestWorkspace.open('Volunteer', '/dashboard/profile');
    ws.reply('GET', PROFILE, profile({ dateOfBirth: '1995-05-01T00:00:00Z' }));
    ws.reply('GET', '/api/skills', SKILLS);
    for (const value of ['Amman', 'May 1, 1995', 'First aid', 'Not added yet']) {
      expect(ws.page.querySelector('dl')?.textContent).toContain(value);
    }
    expect(ws.page.querySelector('[data-testid="profile-hours"]')?.textContent).toBe('8.5');
    expect(ws.page.querySelector('input, textarea')).toBeNull();

    ws.click('Edit profile');
    expect(ws.page.querySelector<HTMLInputElement>('#pr-city')?.value).toBe('Amman');
    expect(button('Save changes')?.disabled).toBe(true);
    await ws.enter('#pr-city', 'Irbid');
    expect(button('Save changes')?.disabled).toBe(false);
    await ws.enter('#pr-city', 'Amman');
    expect(button('Save changes')?.disabled).toBe(true);
    ws.click('Cooking');
    expect(button('Save changes')?.disabled).toBe(false);

    // Cancel forgets the edit.
    ws.click('Cancel');
    expect(ws.page.querySelector('dl')?.textContent).not.toContain('Cooking');
    ws.click('Edit profile');
    expect(button('Save changes')?.disabled).toBe(true);
  });

  it('saves only what changed, then shows the updated profile', async () => {
    ws = await TestWorkspace.open('Volunteer', '/dashboard/profile');
    ws.reply('GET', PROFILE, profile());
    ws.reply('GET', '/api/skills', SKILLS);
    ws.click('Edit profile');
    await ws.enter('#pr-bio', 'Hello');
    ws.click('First aid');
    ws.click('Cooking');
    ws.click('Save changes');
    expect(ws.reply('PUT', PROFILE, profile({ bio: 'Hello' })).body).toEqual({
      city: 'Amman',
      dateOfBirth: null,
      bio: 'Hello',
    });
    const request = ws.reply(
      'PUT',
      `${PROFILE}/skills`,
      profile({ bio: 'Hello', skills: [{ id: 4, name: 'Cooking' }] }),
    );
    expect(request.body).toEqual({ skillIds: [4] });
    expect(ws.page.querySelector('form')).toBeNull();
    const details = ws.page.querySelector('dl')?.textContent;
    expect(details).toContain('Hello');
    expect(details).toContain('Cooking');
    expect(details).not.toContain('First aid');
  });

  it('does not offer skills to staff, whose request the API would refuse', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/profile');
    ws.reply('GET', PROFILE, profile({ skills: [] }));
    expect(ws.page.textContent).not.toContain('Skills');
    ws.click('Edit profile');
    expect(ws.page.textContent).not.toContain('My skills');
    expect(ws.page.querySelector('#pr-city')).toBeTruthy();
  });

  it('uploads a chosen photo with the save, as multipart field "file"', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/profile');
    ws.reply('GET', PROFILE, profile());
    ws.click('Edit profile');
    choose(new File(['image'], 'me.png', { type: 'image/png' }));
    expect(ws.page.querySelector('.photo img')?.getAttribute('src')).toBe('blob:photo');
    ws.http.expectNone('/api/FileUpolde/upload-image');
    ws.click('Save changes');
    const request = ws.reply('POST', '/api/FileUpolde/upload-image', {
      photoUrl: '/images/new.png',
    });
    expect((request.body as FormData).get('file')).toBeInstanceOf(File);
    expect(ws.page.querySelector('form')).toBeNull();
    expect(ws.page.querySelector('.photo img')?.getAttribute('src')).toBe('/images/new.png');
    expect(JSON.stringify([{ ...localStorage }, { ...sessionStorage }])).not.toContain('image');
  });

  it('refuses a wrong file before uploading, and replaces a photo that does not load', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/profile');
    ws.reply('GET', PROFILE, profile({ photoUrl: '/images/old.png' }));
    ws.page.querySelector('.photo img')?.dispatchEvent(new Event('error'));
    ws.harness.detectChanges();
    expect(ws.page.querySelector('.photo img')).toBeNull();
    expect(ws.page.textContent).toContain('Your photo could not be loaded.');

    ws.click('Edit profile');
    choose(new File(['text'], 'notes.txt'));
    expect(ws.page.querySelector('#pr-photo-error')?.textContent).toContain(
      'JPG, PNG, GIF or WebP',
    );
    choose(new File([new Uint8Array(2 * 1024 * 1024 + 1)], 'big.png'));
    expect(ws.page.querySelector('#pr-photo-error')?.textContent).toContain('up to 2 MB');
    expect(button('Save changes')?.disabled).toBe(true);
  });

  it('stays in the form after a refusal, and saves again only what is left', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/profile');
    ws.reply('GET', PROFILE, profile());
    ws.click('Edit profile');
    await ws.enter('#pr-city', 'Irbid');
    choose(new File(['image'], 'me.png'));
    ws.click('Save changes');
    ws.reply('POST', '/api/FileUpolde/upload-image', { photoUrl: '/images/new.png' });
    ws.refuse('PUT', PROFILE, 400, 'City is not valid.');
    expect(ws.page.querySelector('.alert-danger')?.textContent).toContain('City is not valid.');
    expect(ws.page.querySelector<HTMLInputElement>('#pr-city')?.value).toBe('Irbid');
    ws.click('Save changes');
    ws.http.expectNone('/api/FileUpolde/upload-image');
    ws.reply('PUT', PROFILE, profile({ city: 'Irbid', photoUrl: '/images/new.png' }));
    expect(ws.page.querySelector('dl')?.textContent).toContain('Irbid');
  });
});
