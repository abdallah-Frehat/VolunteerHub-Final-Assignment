import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { testToken } from '../Core/test-jwt';
import { SessionService } from '../Services/session.service';
import { authInterceptor } from './auth.interceptor';

describe('F29 authInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;
  let session: SessionService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
    session = TestBed.inject(SessionService);
    session.clear();
  });

  afterEach(() => {
    controller.verify();
    session.clear();
  });

  it('leaves anonymous API calls without an Authorization header', () => {
    http.get('/api/events').subscribe();
    const request = controller.expectOne('/api/events');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({ items: [] });
  });

  it('attaches Authorization: Bearer only when a valid token exists', () => {
    session.acceptLogin({
      token: testToken('Admin'),
      expiresAt: '2100-01-01T00:00:00.000Z',
    });
    http.get('/api/dashboard/kpis').subscribe();
    const request = controller.expectOne('/api/dashboard/kpis');
    expect(request.request.headers.get('Authorization')).toBe(
      `Bearer ${testToken('Admin')}`,
    );
    request.flush({ activeVolunteers: 1 });
  });

  it('does not leak the Bearer token to third-party origins', () => {
    session.acceptLogin({
      token: testToken('Admin'),
      expiresAt: '2100-01-01T00:00:00.000Z',
    });
    http.get('https://third-party.example/data').subscribe();
    const request = controller.expectOne('https://third-party.example/data');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush({});
  });
});
