import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { ResetPasswordComponent } from './reset-password';

describe('ResetPasswordComponent', () => {
  async function setup(query: Record<string, string>) {
    await TestBed.configureTestingModule({
      imports: [ResetPasswordComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap: convertToParamMap(query) } },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(ResetPasswordComponent);
    await fixture.whenStable();
    return { fixture, http: TestBed.inject(HttpTestingController) };
  }

  it('shows a clear message and no form when the link has no token', async () => {
    const { fixture } = await setup({});
    expect(fixture.nativeElement.textContent).toContain('invalid or has expired');
    expect(fixture.nativeElement.querySelector('form')).toBeNull();
  });

  it('shows an error under each field when both are empty', async () => {
    const { fixture, http } = await setup({ token: 'abc' });
    fixture.componentInstance.submit();
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toContain('Use 8 to 100 characters.');
    expect(fixture.nativeElement.textContent).toContain('Confirm your new password.');
    http.verify();
  });

  it('sends nothing when the passwords do not match', async () => {
    const { fixture, http } = await setup({ token: 'abc' });
    fixture.componentInstance.form.setValue({ password: 'Pass1234', confirmPassword: 'Pass9999' });
    fixture.componentInstance.submit();
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toContain('Passwords do not match.');
    http.verify();
  });

  it('saves the new password and goes to Login', async () => {
    const { fixture, http } = await setup({ token: 'abc' });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    fixture.componentInstance.form.setValue({ password: 'Pass1234', confirmPassword: 'Pass1234' });
    fixture.componentInstance.submit();

    const request = http.expectOne('/api/auth/reset-password');
    expect(request.request.body).toEqual({
      token: 'abc',
      password: 'Pass1234',
      confirmPassword: 'Pass1234',
    });
    request.flush({ message: 'Changed.' });
    expect(navigate).toHaveBeenCalledWith('/auth/login');
    http.verify();
  });
});
