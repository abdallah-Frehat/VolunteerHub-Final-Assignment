import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { LoginRequestDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ToastService } from '../../Core/Services/toast.service';
import { EMAIL_NOT_VERIFIED, ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';

/** The API sends at most one confirmation email a minute to the same address. */
const RESEND_WAIT = 60_000;

/** F28 / F30 / F38: real login and registration forms wired to AuthController via ApiClient. */
@Component({
  selector: 'app-auth',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './auth.html',
  styleUrl: './auth.css',
})
export class AuthComponent {
  private readonly fb = inject(FormBuilder);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  readonly session = inject(SessionService);
  readonly registerMode = this.route.snapshot.data['register'] === true;
  readonly visible = signal(false);
  readonly submitted = signal(false);
  readonly busy = signal(false);
  readonly inlineError = signal('');
  /** The API's answer for an address that is already registered, shown under the email field. */
  readonly emailError = signal('');
  /** Set while the account waits for the code sent to its email address. */
  readonly unconfirmedEmail = signal('');
  readonly resendWaits = signal(false);
  /** False when the API could not send the email, so nobody waits for a code that never comes. */
  readonly codeSent = signal(true);
  private resendTimer?: ReturnType<typeof setTimeout>;
  /** Kept only in memory, to sign in right after the code. */
  private credentials: LoginRequestDto = { email: '', password: '' };

  readonly codeForm = this.fb.nonNullable.group({
    code: ['', [Validators.required, Validators.pattern(/^\s*\d{6}\s*$/)]],
  });

  // F32: client-side rules mirror LoginRequestDtoValidator and RegisterRequestDtoValidator.
  readonly loginForm = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150)]],
    password: ['', [Validators.required]],
  });

  readonly registerForm = this.fb.nonNullable.group({
    fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(150)]],
    phoneNumber: ['', [Validators.required, Validators.pattern(/^\+?[0-9\s\-]{7,20}$/)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150)]],
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(100)]],
    confirmPassword: ['', [Validators.required]],
  });

  constructor() {
    this.destroyRef.onDestroy(() => clearTimeout(this.resendTimer));
  }

  submit(): void {
    this.submitted.set(true);
    this.inlineError.set('');
    this.emailError.set('');
    if (this.busy()) return;
    if (this.registerMode) {
      if (this.registerForm.invalid || this.passwordMismatch()) return;
      const body = this.registerForm.getRawValue();
      this.busy.set(true);
      this.api
        .register(body)
        .pipe(finalize(() => this.busy.set(false)))
        .subscribe({
          next: ({ email, emailSent }) => {
            this.credentials = { email, password: body.password };
            this.askForCode();
            this.onCodeSent(emailSent);
          },
          error: (error: unknown) => {
            const info = this.errors.report(error);
            if (info.status === 409) this.emailError.set(info.message);
            else this.inlineError.set(info.message);
          },
        });
      return;
    }
    if (this.loginForm.invalid) return;
    this.credentials = this.loginForm.getRawValue();
    this.signIn();
  }

  submitCode(): void {
    this.submitted.set(true);
    this.inlineError.set('');
    if (this.busy() || this.codeForm.invalid) return;
    this.busy.set(true);
    this.api
      .verifyEmail(this.credentials.email, this.codeForm.getRawValue().code.trim())
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: () => this.signIn(),
        error: (error: unknown) => this.inlineError.set(this.errors.report(error).message),
      });
  }

  onBackToSignIn(): void {
    this.unconfirmedEmail.set('');
    this.inlineError.set('');
    this.submitted.set(false);
    void this.router.navigate(['/auth/login'], { queryParamsHandling: 'preserve' });
  }

  resend(): void {
    this.inlineError.set('');
    this.waitBeforeResend();
    this.api
      .resendVerification(this.credentials.email)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ emailSent }) => this.onCodeSent(emailSent),
        error: (error: unknown) => {
          this.inlineError.set(this.errors.report(error).message);
          this.allowResend();
        },
      });
  }

  private askForCode(): void {
    this.submitted.set(false);
    this.codeForm.reset();
    this.unconfirmedEmail.set(this.credentials.email);
  }

  private onCodeSent(sent: boolean): void {
    this.codeSent.set(sent);
    if (sent) this.waitBeforeResend();
    else this.allowResend();
  }

  private allowResend(): void {
    clearTimeout(this.resendTimer);
    this.resendWaits.set(false);
  }

  private waitBeforeResend(): void {
    clearTimeout(this.resendTimer);
    this.resendWaits.set(true);
    this.resendTimer = setTimeout(() => this.allowResend(), RESEND_WAIT);
  }

  passwordMismatch(): boolean {
    const { password, confirmPassword } = this.registerForm.getRawValue();
    return password !== confirmPassword;
  }

  /** F28: clears the browser-only Hangfire cookie as well as the local session. */
  logout(): void {
    this.api.logout().subscribe({ next: () => undefined, error: () => undefined });
    this.session.clear();
  }

  private signIn(): void {
    this.busy.set(true);
    this.api
      .login(this.credentials)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: (response) => {
          try {
            this.session.acceptLogin(response);
          } catch (error: unknown) {
            this.inlineError.set(this.errors.report(error).message);
            return;
          }
          this.toast.success('You are signed in.', 'Welcome');
          void this.router.navigateByUrl(this.returnUrl());
        },
        error: (error: unknown) => {
          const info = this.errors.report(error);
          if (info.title !== EMAIL_NOT_VERIFIED) {
            this.inlineError.set(info.message);
            return;
          }
          this.askForCode();
          this.resend();
        },
      });
  }

  /** A requested page first; otherwise the overview, which greets the user by name. */
  private returnUrl(): string {
    const target = this.route.snapshot.queryParamMap.get('returnUrl');
    if (target && target.startsWith('/') && !target.startsWith('//')) return target;
    return '/dashboard';
  }
}
