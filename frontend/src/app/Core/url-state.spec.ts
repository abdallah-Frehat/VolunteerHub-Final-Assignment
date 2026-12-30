import { HttpRequest, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../app.routes';
import { authInterceptor } from '../Interceptors/auth.interceptor';
import { SessionService } from '../Services/session.service';
import { testEvent } from './test-events';
import { testToken } from './test-jwt';

describe('F25 URL-driven event state', () => {
  let http: HttpTestingController;
  let router: Router;
  let session: SessionService;

  /** The events page reads the same endpoint once more, with the largest page, for its City options. */
  const isCityRead = (req: HttpRequest<unknown>) =>
    req.url === '/api/events' && req.params.get('pageSize') === '50';
  const isListRead = (req: HttpRequest<unknown>) => req.url === '/api/events' && !isCityRead(req);
  const answerCities = (cities: string[]) =>
    http
      .match(isCityRead)
      .filter((request) => !request.cancelled)
      .forEach((request) =>
        request.flush({
          items: cities.map((city, id) => testEvent({ id, city })),
          page: 1,
          pageSize: 50,
          total: cities.length,
        }),
      );

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    session = TestBed.inject(SessionService);
    session.clear();
  });

  afterEach(() => {
    answerCities([]);
    http.verify();
    session.clear();
  });

  it('restores search, city, skillId, dates, sort and page from queryParamMap', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(
      '/events?search=garden&city=Amman&skillId=3&fromDate=2027-01-01&toDate=2027-12-31&sortBy=startDate&sortDir=desc&page=2&pageSize=25',
    );
    const request = http.expectOne(isListRead);
    const sent = Object.fromEntries(
      request.request.params.keys().map((key) => [key, request.request.params.get(key)]),
    );
    expect(sent).toEqual({
      search: 'garden',
      city: 'Amman',
      skillId: '3',
      fromDate: '2027-01-01',
      toDate: '2027-12-31T23:59:59',
      sortBy: 'startDate',
      sortDir: 'desc',
      page: '2',
      pageSize: '25',
    });
    request.flush({ items: [], page: 2, pageSize: 25, total: 0 });
    harness.detectChanges();
    const root = harness.routeNativeElement as HTMLElement;
    const value = (selector: string) => (root.querySelector(selector) as HTMLInputElement).value;
    expect(value('input[type="search"]')).toBe('garden');
    expect(value('#q-city')).toBe('Amman');
    expect(value('#q-skill')).toBe('3');
    expect(value('#q-from')).toBe('2027-01-01');
    expect(value('#q-to')).toBe('2027-12-31');
    expect(value('#q-sort')).toBe('startDate:desc');
    expect(value('#q-size')).toBe('25');
  });

  it('writes filter changes back to the query string and returns to page 1', async () => {
    const flush = () =>
      http
        .expectOne(isListRead)
        .flush({ items: [], page: 1, pageSize: 10, total: 0 });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/events?city=Amman&page=2');
    flush();
    answerCities(['Amman', 'Irbid']);
    harness.detectChanges();
    const root = harness.routeNativeElement as HTMLElement;
    const from = root.querySelector('#q-from') as HTMLInputElement;
    from.value = '2027-05-01';
    from.dispatchEvent(new Event('input', { bubbles: true }));
    await vi.waitFor(() => expect(router.url).toContain('fromDate=2027-05-01'));
    flush();
    expect(router.url).toContain('city=Amman');
    expect(router.url).toContain('page=1');

    const city = root.querySelector('#q-city') as HTMLSelectElement;
    city.value = 'Irbid';
    city.dispatchEvent(new Event('change', { bubbles: true }));
    await vi.waitFor(() => expect(router.url).toContain('city=Irbid'));
    const request = http.expectOne(isListRead);
    expect(request.request.params.get('city')).toBe('Irbid');
    expect(request.request.params.get('fromDate')).toBe('2027-05-01');
    request.flush({ items: [], page: 1, pageSize: 10, total: 0 });
  });

  it('typing in the search box updates the URL and sends the search to the API', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/events');
    const initial = http.expectOne(isListRead);
    expect(initial.request.params.has('search')).toBe(false);
    initial.flush({ items: [], page: 1, pageSize: 10, total: 0 });
    harness.detectChanges();
    expect(router.url).toBe('/events');

    const root = harness.routeNativeElement as HTMLElement;
    const search = root.querySelector('input[type="search"]') as HTMLInputElement;
    search.value = 'garden';
    search.dispatchEvent(new Event('input', { bubbles: true }));
    await vi.waitFor(() =>
      expect(router.parseUrl(router.url).queryParams['search']).toBe('garden'),
    );
    const request = http.expectOne(isListRead);
    expect(request.request.method).toBe('GET');
    expect(request.request.params.get('search')).toBe('garden');
    request.flush({ items: [], page: 1, pageSize: 10, total: 0 });
  });

  it('loads the record identified by :id from the URL through ApiClient', async () => {
    session.acceptLogin({ token: testToken('Admin'), expiresAt: '2100-01-01T00:00:00.000Z' });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/events/42');
    const request = http.expectOne('/api/events/42');
    expect(request.request.headers.get('Authorization')).toBe(`Bearer ${testToken('Admin')}`);
    request.flush({
      id: 42,
      title: 'Spring clean-up',
      description: 'Clean the park together.',
      city: 'Amman',
      status: 'Published',
      shifts: [],
      requiredSkills: [],
    });
    harness.detectChanges();
    expect((harness.routeNativeElement as HTMLElement).textContent).toContain('Spring clean-up');
  });
});
