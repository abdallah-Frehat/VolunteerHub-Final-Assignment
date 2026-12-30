import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ToastService } from '../Core/Services/toast.service';
import { testToken } from '../Core/test-jwt';
import { ErrorService } from '../Services/error.service';
import { SessionService } from '../Services/session.service';
import { authInterceptor } from './auth.interceptor';
import { errorInterceptor } from './error.interceptor';

describe('F30 global errorInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;
  let errors: ErrorService;
  let session: SessionService;
  let toast: ToastService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor, errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
    errors = TestBed.inject(ErrorService);
    session = TestBed.inject(SessionService);
    toast = TestBed.inject(ToastService);
    session.clear();
    toast.clear();
    errors.dismiss();
  });

  afterEach(() => {
    controller.verify();
    session.clear();
    toast.clear();
  });

  it('maps each forced backend status to a toast with the backend message and recovery action', () => {
    for (const status of [400, 401, 403, 404, 409]) {
      toast.clear();
      let caught: HttpErrorResponse | undefined;
      http.get('/api/events').subscribe({ error: (error: HttpErrorResponse) => (caught = error) });
      controller.expectOne('/api/events').flush(
        { statusCode: status, title: `Title ${status}`, message: `Backend message ${status}` },
        { status, statusText: `Title ${status}` },
      );
      expect(caught?.status).toBe(status);
      expect(errors.notice()?.status).toBe(status);
      const item = toast.items().find((entry) => entry.message.includes(`Backend message ${status}`));
      expect(item).toBeDefined();
      expect(item?.title).toBe(`Title ${status}`);
      expect(item?.message.length).toBeGreaterThan(`Backend message ${status}`.length);
    }
  });

  it('clears the session on a 401 so guards block subsequent workspace navigation', async () => {
    session.acceptLogin({ token: testToken('Admin'), expiresAt: '2100-01-01T00:00:00.000Z' });
    http.get('/api/admin/users').subscribe({ error: () => undefined });
    const request = controller.expectOne('/api/admin/users');
    expect(request.request.headers.get('Authorization')).toBe(`Bearer ${testToken('Admin')}`);
    request.flush(
      { statusCode: 401, title: 'Unauthorized', message: 'Token expired' },
      { status: 401, statusText: 'Unauthorized' },
    );
    expect(session.session()).toBeNull();
    expect(session.isAuthenticated()).toBe(false);
  });

  it('does not duplicate the toast when a component also reports the same HttpErrorResponse', () => {
    let failure: HttpErrorResponse | undefined;
    http.get('/api/events/999').subscribe({
      error: (error: HttpErrorResponse) => {
        failure = error;
        errors.report(error);
      },
    });
    controller.expectOne('/api/events/999').flush(
      { statusCode: 404, title: 'Not found', message: 'Event not found' },
      { status: 404, statusText: 'Not Found' },
    );
    expect(failure).toBeDefined();
    expect(toast.items().filter((item) => item.message.includes('Event not found')).length).toBe(1);
  });

  it('does not intercept errors from third-party origins', () => {
    let caught: HttpErrorResponse | undefined;
    http.get('https://third-party.example/data').subscribe({
      error: (error: HttpErrorResponse) => (caught = error),
    });
    controller.expectOne('https://third-party.example/data').flush('nope', { status: 500, statusText: 'Error' });
    expect(caught?.status).toBe(500);
    expect(toast.items().length).toBe(0);
  });
});
