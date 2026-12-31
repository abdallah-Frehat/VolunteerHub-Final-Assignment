import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { ApiClient } from '../../../Services/api-client';
import { ErrorService } from '../../../Services/error.service';

@Component({
  selector: 'app-forgot-password',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './forgot-password.html',
  styleUrl: '../../auth/auth.css',
})
export class ForgotPasswordComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);

  readonly submitted = signal(false);
  readonly busy = signal(false);
  readonly successMessage = signal('');
  readonly inlineError = signal('');

  readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150)]],
  });

  submit(): void {
    this.submitted.set(true);
    this.inlineError.set('');
    this.successMessage.set('');
    if (this.busy() || this.form.invalid) return;

    this.busy.set(true);
    this.api
      .forgotPassword(this.form.getRawValue().email)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: ({ message }) => this.successMessage.set(message),
        error: (error: unknown) => this.inlineError.set(this.errors.report(error).message),
      });
  }
}