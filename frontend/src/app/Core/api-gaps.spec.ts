import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../app.routes';
import { testToken } from './test-jwt';
import { SessionService } from '../Services/session.service';
import { ApiGapNoticeComponent } from '../Shared/Components/api-gap-notice/api-gap-notice.component';
import { API_GAPS, findApiGap } from './api-gaps';

describe('F34 verified API-gap register', () => {
  it('records every verified gap with required data, owner, resolution and decision', () => {
    expect(API_GAPS.map((gap) => gap.id)).toEqual([
      'auth-me',
      'volunteer-dashboard',
      'audit-log',
      'report-export',
      'public-skills',
    ]);
    for (const gap of API_GAPS) {
      expect(gap.briefExpectation.length).toBeGreaterThan(10);
      expect(gap.verifiedBackendState.length).toBeGreaterThan(10);
      expect(gap.requiredFrontendData.length).toBeGreaterThan(10);
      expect(gap.owner.length).toBeGreaterThan(3);
      expect(gap.resolution.length).toBeGreaterThan(3);
      expect(gap.decision.length).toBeGreaterThan(10);
    }
    expect(findApiGap('audit-log')?.resolution).toBe('Endpoint required');
    // F43: GET /api/me/shifts is merged and integrated, so it is no longer a gap.
    expect(findApiGap('my-shifts')).toBeUndefined();
    // Stage 5: `mine` / `status`, the shift roster, occupied places and /images are integrated too.
    for (const id of [
      'managed-events',
      'shift-attendance',
      'shift-capacity-after-check-in',
      'profile-photo-file',
    ]) {
      expect(findApiGap(id)).toBeUndefined();
    }
    expect(findApiGap('report-export')?.resolution).toBe('Not a gap — browser export');
  });

  it('shows an honest blocker instead of demo rows for a registered gap', () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { data: { gap: 'audit-log' } } } },
      ],
    });
    const fixture = TestBed.createComponent(ApiGapNoticeComponent);
    fixture.detectChanges();
    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain(findApiGap('audit-log')?.briefExpectation);
    expect(text).toContain('Endpoint required');
    expect(text).toContain('No demo rows or simulated success');
  });

  it('F43: the My shifts route calls the real endpoint and shows no blocker', async () => {
    await TestBed.configureTestingModule({
      providers: [provideRouter(routes), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    const session = TestBed.inject(SessionService);
    session.clear();
    session.acceptLogin({ token: testToken('Volunteer'), expiresAt: '2100-01-01T00:00:00.000Z' });

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/my-shifts');
    TestBed.inject(HttpTestingController).expectOne('/api/me/shifts').flush([]);
    harness.detectChanges();
    expect(harness.routeNativeElement?.querySelector('app-api-gap-notice')).toBeNull();
    expect(harness.routeNativeElement?.textContent).toContain('No shift requests yet');
    session.clear();
  });
});
