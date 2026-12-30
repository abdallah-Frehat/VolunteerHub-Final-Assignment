import { HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../app.routes';
import { authInterceptor } from '../Interceptors/auth.interceptor';
import { errorInterceptor } from '../Interceptors/error.interceptor';
import { EventResponseDto, Role } from '../Models';
import { SessionService } from '../Services/session.service';
import { ToastService } from './Services/toast.service';
import { testToken } from './test-jwt';

/** Opens a real workspace route as one role, for unit tests only. The test user has id 7. */
export class TestWorkspace {
  private constructor(
    readonly harness: RouterTestingHarness,
    readonly http: HttpTestingController,
  ) {}

  static async open(role: Role, url: string): Promise<TestWorkspace> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(withInterceptors([authInterceptor, errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    TestBed.inject(SessionService).acceptLogin({
      token: testToken(role),
      expiresAt: '2100-01-01T00:00:00Z',
    });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url);
    return new TestWorkspace(harness, TestBed.inject(HttpTestingController));
  }

  get root(): HTMLElement {
    return this.harness.fixture.nativeElement as HTMLElement;
  }

  get page(): HTMLElement {
    return this.root.querySelector('main') ?? this.root;
  }

  get url(): string {
    return TestBed.inject(Router).url;
  }

  get toasts(): string[] {
    return TestBed.inject(ToastService)
      .items()
      .map((toast) => toast.message);
  }

  /** Answers the one open request for this method and path, and returns it. */
  reply(method: string, path: string, body: object | Blob | null) {
    const request = this.http.expectOne((item) => item.method === method && item.url === path);
    request.flush(body);
    this.harness.detectChanges();
    return request.request;
  }

  /** Answers with the backend's ErrorResponseDto shape. */
  refuse(method: string, path: string, statusCode: number, message: string) {
    const request = this.http.expectOne((item) => item.method === method && item.url === path);
    const dto = { statusCode, title: 'Refused', message };
    request.flush(request.request.responseType === 'blob' ? new Blob([JSON.stringify(dto)]) : dto, {
      status: statusCode,
      statusText: 'Refused',
    } satisfies Partial<HttpErrorResponse>);
    this.harness.detectChanges();
    return request.request;
  }

  replyEvents(items: EventResponseDto[], total = items.length) {
    return this.reply('GET', '/api/events', { items, page: 1, pageSize: 50, total });
  }

  /** Clicks the button or link with this exact text or accessible name. */
  click(name: string, within: ParentNode = this.root): void {
    const found = Array.from(within.querySelectorAll<HTMLElement>('button, a')).find(
      (item) => item.textContent?.trim() === name || item.getAttribute('aria-label') === name,
    );
    if (!found) throw new Error(`No button or link “${name}”`);
    found.click();
    this.harness.detectChanges();
  }

  confirm(): void {
    const buttons = this.root.querySelectorAll<HTMLElement>('app-confirm-dialog-shell button');
    if (!buttons.length) throw new Error('No open dialog');
    buttons[buttons.length - 1].click();
    this.harness.detectChanges();
  }

  /** Types into, or selects from, a control and fires the events a browser would. */
  async enter(selector: string, value: string): Promise<void> {
    const control = this.root.querySelector<HTMLInputElement>(selector);
    if (!control) throw new Error(`No control ${selector}`);
    control.value = value;
    control.dispatchEvent(new Event('input', { bubbles: true }));
    control.dispatchEvent(new Event('change', { bubbles: true }));
    await this.settle();
  }

  async settle(): Promise<void> {
    await this.harness.fixture.whenStable();
    this.harness.detectChanges();
  }

  /** Every workspace page reads the header badge; nothing else may stay unanswered. */
  close(): void {
    this.http
      .match('/api/notifications/unread-count')
      .filter((request) => !request.cancelled)
      .forEach((request) => request.flush({ count: 0 }));
    this.http.verify();
    TestBed.inject(ToastService).clear();
    TestBed.inject(SessionService).clear();
  }
}
