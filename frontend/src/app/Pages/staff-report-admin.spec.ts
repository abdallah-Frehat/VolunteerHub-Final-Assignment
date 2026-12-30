import { AdminUserListItemDto } from '../Models';
import { TestWorkspace } from '../Core/test-workspace';
import { XLSX_MIME, buildXlsx } from '../Core/xlsx';

const read = (blob: Blob) =>
  new Promise<string>((resolve) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as string);
    reader.readAsText(blob);
  });

describe('F56 hours report', () => {
  let ws: TestWorkspace;
  afterEach(() => ws?.close());

  const rows = [
    {
      volunteerId: 4,
      fullName: 'Lina & Co',
      email: 'lina@example.test',
      shiftsAttended: 2,
      totalHours: 0.1,
    },
    {
      volunteerId: 5,
      fullName: '=1+1',
      email: 'omar@example.test',
      shiftsAttended: 1,
      totalHours: 0.2,
    },
  ];

  it('writes a workbook with numbers as numbers and text that cannot become a formula', async () => {
    const file = buildXlsx('Hours', [
      ['Name', 'Hours'],
      ['=1+1 <b>\u0001', 2.5],
    ]);
    expect(file.type).toBe(XLSX_MIME);
    const content = await read(file);
    expect(content.startsWith('PK')).toBe(true);
    expect(content).toContain('<t xml:space="preserve">=1+1 &lt;b&gt;</t>');
    expect(content).toContain('<c><v>2.5</v></c>');
    expect(content).not.toContain('<f>');
  });

  it('requests the chosen dates and exports exactly those dates and rows', async () => {
    ws = await TestWorkspace.open(
      'Coordinator',
      '/dashboard/coordinator/reports?from=2026-11-01&to=2026-11-30',
    );
    const request = ws.reply('GET', '/api/reports/volunteer-hours', rows);
    expect(request.params.toString()).toBe('from=2026-11-01&to=2026-11-30');
    expect(ws.page.querySelector('[data-testid="report-total"]')?.textContent?.trim()).toBe('0.3');

    let file: Blob | undefined;
    let name = '';
    URL.createObjectURL = (blob) => ((file = blob as Blob), 'blob:report');
    URL.revokeObjectURL = () => undefined;
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      name = this.download;
    });
    ws.click('Export to Excel');
    click.mockRestore();
    expect(name).toBe('volunteer-hours_2026-11-01_2026-11-30.xlsx');
    const content = await read(file!);
    for (const text of ['2026-11-01', '2026-11-30', 'Lina &amp; Co', '=1+1', '<v>0.3</v>']) {
      expect(content).toContain(text);
    }
  });

  it('defaults to the current month and never requests a reversed range', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/admin/reports');
    expect(ws.url).toBe('/dashboard/coordinator/reports');
    const today = new Date().toISOString().slice(0, 10);
    const request = ws.reply('GET', '/api/reports/volunteer-hours', []);
    expect(request.params.get('from')).toBe(`${today.slice(0, 8)}01`);
    expect(request.params.get('to')).toBe(today);
    expect(ws.page.textContent).toContain('No credited hours in these dates');
    expect(ws.page.querySelector<HTMLButtonElement>('header .btn-primary')?.disabled).toBe(true);

    await ws.enter('#hr-from', '2099-01-01');
    ws.http.expectNone('/api/reports/volunteer-hours');
    expect(ws.page.textContent).toContain('must not be before the start date');
  });
});

describe('F57 users', () => {
  let ws: TestWorkspace;
  afterEach(() => ws.close());

  const user = (overrides: Partial<AdminUserListItemDto> = {}): AdminUserListItemDto => ({
    id: 20,
    fullName: 'Lina Haddad',
    email: 'lina@example.test',
    phoneNumber: null,
    roleName: 'Volunteer',
    isActive: true,
    createdAt: '2026-01-01T00:00:00Z',
    ...overrides,
  });
  const page = (items: AdminUserListItemDto[]) => ({
    items,
    page: 1,
    pageSize: 10,
    totalCount: items.length,
    totalPages: 1,
  });

  it('sends the exact filters and goes back to page 1 when a filter changes', async () => {
    ws = await TestWorkspace.open(
      'Admin',
      '/dashboard/admin/users?search=li&role=Volunteer&isActive=false&page=2',
    );
    const request = ws.reply('GET', '/api/admin/users', page([user()]));
    expect(request.params.toString()).toBe(
      'search=li&role=Volunteer&isActive=false&page=2&pageSize=10',
    );
    await ws.enter('#au-role', 'Coordinator');
    const next = ws.reply('GET', '/api/admin/users', page([]));
    expect(next.params.get('role')).toBe('Coordinator');
    expect(next.params.get('page')).toBe('1');
  });

  it('changes a role after confirmation and reads the list again', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/admin/users');
    ws.reply('GET', '/api/admin/users', page([user()]));
    await ws.enter('li select', 'Coordinator');
    ws.http.expectNone((request) => request.method === 'PUT');
    expect(ws.page.querySelector<HTMLSelectElement>('li select')?.value).toBe('Volunteer');
    ws.confirm();
    const request = ws.reply('PUT', '/api/admin/users/20/role', {
      userId: 20,
      fullName: 'Lina Haddad',
      email: 'lina@example.test',
      newRole: 'Coordinator',
      updatedByAdminId: 7,
    });
    expect(request.body).toEqual({ roleName: 'Coordinator' });
    ws.reply('GET', '/api/admin/users', page([user({ roleName: 'Coordinator' })]));
    expect(ws.page.querySelector<HTMLSelectElement>('li select')?.value).toBe('Coordinator');
  });

  it('deactivates, and shows the refusal of a change to the own account', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/admin/users');
    ws.reply(
      'GET',
      '/api/admin/users',
      page([user(), user({ id: 7, fullName: 'Ada Admin', roleName: 'Admin' })]),
    );
    ws.click('Deactivate Lina Haddad');
    ws.confirm();
    expect(ws.reply('PATCH', '/api/admin/users/20/active-status', null).body).toEqual({
      isActive: false,
    });
    ws.reply(
      'GET',
      '/api/admin/users',
      page([user({ isActive: false }), user({ id: 7, fullName: 'Ada Admin', roleName: 'Admin' })]),
    );
    expect(ws.page.textContent).toContain('Inactive');

    ws.click('Deactivate Ada Admin');
    ws.confirm();
    ws.refuse(
      'PATCH',
      '/api/admin/users/7/active-status',
      400,
      'Admin cannot deactivate their own account',
    );
    expect(ws.page.querySelector('[role="alert"]')?.textContent).toContain(
      'Admin cannot deactivate their own account',
    );
  });

  it('no longer offers a page for background jobs', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/admin/skills');
    ws.reply('GET', '/api/skills', []);
    expect(ws.root.querySelector('app-dashboard-sidebar')?.textContent).not.toContain('jobs');
  });

  it('keeps Admin screens away from the other roles', async () => {
    ws = await TestWorkspace.open('Coordinator', '/dashboard/admin/users');
    expect(ws.url).toContain('/access-denied');
    await ws.harness.navigateByUrl('/dashboard/admin/skills');
    expect(ws.url).toContain('/access-denied');
    ws.http.expectNone((request) => request.url.startsWith('/api/admin'));
  });
});

describe('F58 skills', () => {
  let ws: TestWorkspace;
  afterEach(() => ws.close());

  it('creates, renames and deletes, and shows a duplicate name', async () => {
    ws = await TestWorkspace.open('Admin', '/dashboard/admin/skills');
    ws.reply('GET', '/api/skills', [{ id: 3, name: 'First aid' }]);

    ws.click('Add skill');
    expect(ws.page.textContent).toContain('Enter a name of 1 to 100 characters.');
    await ws.enter('#sk-name', 'First aid');
    ws.click('Add skill');
    ws.refuse('POST', '/api/skills', 409, 'A skill with this name already exists.');
    expect(ws.page.querySelector('#sk-error')?.textContent).toContain(
      'A skill with this name already exists.',
    );

    await ws.enter('#sk-name', ' Cooking ');
    ws.click('Add skill');
    expect(ws.reply('POST', '/api/skills', { id: 4, name: 'Cooking' }).body).toEqual({
      name: 'Cooking',
    });
    ws.reply('GET', '/api/skills', [
      { id: 3, name: 'First aid' },
      { id: 4, name: 'Cooking' },
    ]);

    ws.click('Rename Cooking');
    await ws.enter('#sk-name', 'Baking');
    ws.click('Save name');
    expect(ws.reply('PUT', '/api/skills/4', { id: 4, name: 'Baking' }).body).toEqual({
      name: 'Baking',
    });
    ws.reply('GET', '/api/skills', [
      { id: 3, name: 'First aid' },
      { id: 4, name: 'Baking' },
    ]);

    ws.click('Delete Baking');
    expect(ws.root.querySelector('app-confirm-dialog')?.textContent).toContain(
      'every event and volunteer profile',
    );
    ws.confirm();
    ws.refuse('DELETE', '/api/skills/4', 404, 'Skill 4 was not found.');
    expect(ws.page.querySelector('[role="alert"].alert')?.textContent).toContain(
      'Skill 4 was not found.',
    );
    ws.reply('GET', '/api/skills', [{ id: 3, name: 'First aid' }]);
    expect(ws.page.textContent).not.toContain('Baking');
  });
});
