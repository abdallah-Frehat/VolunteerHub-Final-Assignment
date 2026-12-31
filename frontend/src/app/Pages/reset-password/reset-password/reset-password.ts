import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { ToastService } from '../../../Core/Services/toast.service';
import { ApiClient } from '../../../Services/api-client';
import { ErrorService } from '../../../Services/error.service';

@Component({
  selector: 'app-reset-password',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './reset-password.html',
  styleUrl: '../../auth/auth.css',
})
export class ResetPasswordComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token') ?? '';
  readonly visible = signal(false);
  readonly submitted = signal(false);
  readonly busy = signal(false);
  readonly inlineError = signal(
    this.token ? '' : 'This reset link is invalid or has expired. Request a new one.',
  );

  // The same rules as the Register page.
  readonly form = inject(FormBuilder).nonNullable.group({
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(100)]],
    confirmPassword: ['', [Validators.required]],
  });

  passwordMismatch(): boolean {
    const { password, confirmPassword } = this.form.getRawValue();
    return password !== confirmPassword;
  }

  submit(): void {
    this.submitted.set(true);
    this.inlineError.set('');
    if (this.busy() || this.form.invalid || this.passwordMismatch()) return;

    this.busy.set(true);
    this.api
      .resetPassword({ token: this.token, ...this.form.getRawValue() })
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: ({ message }) => {
          this.toast.success(message, 'Password changed');
          void this.router.navigateByUrl('/auth/login');
        },
        error: (error: unknown) => this.inlineError.set(this.errors.report(error).message),
      });
  }
}