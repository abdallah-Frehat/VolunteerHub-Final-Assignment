import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../app.routes';
import { testToken } from '../Core/test-jwt';
import { authInterceptor } from '../Interceptors/auth.interceptor';
import { SessionService } from '../Services/session.service';
import { EventFormComponent } from './event-form/event-form.component';
import { ProfileComponent } from './profile/profile.component';
import { ShiftFormComponent } from './shift-form/shift-form.component';

describe('F32 typed reactive write forms', () => {
  let http: HttpTestingController;
  let session: SessionService;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    session = TestBed.inject(SessionService);
    session.clear();
    session.acceptLogin({ token: testToken('Admin'), expiresAt: '2100-01-01T00:00:00.000Z' });
  });

  afterEach(() => {
    session.clear();
  });

  it('blocks invalid event dates, capacity/skills before submit and posts a valid body', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/coordinator/events/new');
    http.expectOne('/api/skills').flush([{ id: 1, name: 'First aid' }]);
    harness.detectChanges();

    const component = harness.fixture.debugElement
      .query((node) => node.componentInstance instanceof EventFormComponent)
      ?.componentInstance as EventFormComponent;
    expect(component).toBeTruthy();

    component.submit();
    expect(component.form.invalid).toBe(true);
    expect(component.formError()).toContain('Fix the highlighted fields');
    http.expectNone('/api/events');

    component.form.patchValue({
      title: 'Community garden day',
      description: 'A full day of gardening with neighbours.',
      location: 'City park',
      city: 'Amman',
      startDate: '2027-03-01T10:00',
      endDate: '2027-03-01T09:00',
      requiredSkillIds: [1],
    });
    component.submit();
    expect(component.form.hasError('dateOrder')).toBe(true);
    http.expectNone('/api/events');

    component.form.controls.endDate.setValue('2027-03-01T14:00');
    component.submit();
    const request = http.expectOne('/api/events');
    expect(request.request.method).toBe('POST');
    expect(request.request.body.requiredSkillIds).toEqual([1]);
    expect(request.request.body.startDate).toBeTruthy();
    request.flush({ id: 10, title: 'Community garden day' });
  });

  it('blocks invalid shift capacity and ordered times before submit', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/coordinator/events/10/shifts/new');
    http.expectOne('/api/events/10').flush({ id: 10, title: 'Garden day', shifts: [] });
    harness.detectChanges();

    const component = harness.fixture.debugElement
      .query((node) => node.componentInstance instanceof ShiftFormComponent)
      ?.componentInstance as ShiftFormComponent;
    expect(component).toBeTruthy();

    component.form.patchValue({
      startTime: '2027-03-01T10:00',
      endTime: '2027-03-01T09:00',
      capacity: '0',
    });
    component.submit();
    expect(component.form.controls.capacity.hasError('positiveCapacity')).toBe(true);
    expect(component.form.hasError('dateOrder')).toBe(true);
    http.expectNone('/api/events/10/shifts');

    component.form.patchValue({ endTime: '2027-03-01T12:00', capacity: '6', title: 'Morning' });
    component.submit();
    const request = http.expectOne('/api/events/10/shifts');
    expect(request.request.method).toBe('POST');
    expect(request.request.body.capacity).toBe(6);
    expect(request.request.body.title).toBe('Morning');
    request.flush({ id: 3, eventId: 10, capacity: 6 });
  });

  it('loads and submits the reactive profile form through /api/volunteers/me/profile', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard/profile');
    http.expectOne('/api/volunteers/me/profile').flush({
      id: 7,
      city: 'Amman',
      dateOfBirth: '1995-05-01T00:00:00Z',
      bio: 'Helping locally',
      totalHours: 12,
      photoUrl: null,
      skills: [],
    });
    harness.detectChanges();

    const component = harness.fixture.debugElement
      .query((node) => node.componentInstance instanceof ProfileComponent)
      ?.componentInstance as ProfileComponent;
    component.onEdit();
    expect(component.form.controls.city.value).toBe('Amman');
    component.form.controls.bio.setValue('Updated bio');
    component.submit();
    const request = http.expectOne('/api/volunteers/me/profile');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ city: 'Amman', dateOfBirth: '1995-05-01', bio: 'Updated bio' });
    request.flush({ id: 7, city: 'Amman', bio: 'Updated bio', totalHours: 12, skills: [] });
  });
});
