import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { ErrorResponseDto } from '../Models';
import { ToastService } from '../Core/Services/toast.service';
import { SessionService } from './session.service';

/** Title of EmailNotVerifiedException.cs: the password was right, but the address is not confirmed. */
export const EMAIL_NOT_VERIFIED = 'Email Not Verified';

/** F30: a mapped backend error plus the action the member can take next. */
export interface ApiErrorInfo {
  status: number;
  title: string;
  message: string;
  recovery: string;
}

@Injectable({ providedIn: 'root' })
export class ErrorService {
  private readonly toastService = inject(ToastService);
  private readonly session = inject(SessionService);
  private readonly noticeState = signal<ApiErrorInfo | null>(null);
  /**
   * Guards against duplicate toasts when both the interceptor and a component report the same failure,
   * and keeps the first description, which was made before a 401 cleared the session.
   */
  private readonly reported = new WeakMap<object, ApiErrorInfo>();

  readonly notice = this.noticeState.asReadonly();

  /** Parses ErrorResponseDto(StatusCode, Title, Message) for documented statuses. */
  describe(error: unknown): ApiErrorInfo {
    if (!(error instanceof HttpErrorResponse)) {
      return {
        status: 0,
        title: 'Unexpected error',
        message: error instanceof Error ? error.message : 'Something went wrong. Please try again.',
        recovery: 'Try again, or return to the previous page.',
      };
    }

    const rawBody = error.error as
      | (Partial<ErrorResponseDto> & {
          statusCode?: number;
          title?: string;
          message?: string;
        })
      | string
      | null;
    const body = typeof rawBody === 'object' && rawBody !== null ? rawBody : null;
    const dtoMessage =
      typeof body?.message === 'string' && body.message.trim()
        ? body.message
        : // Angular's own message exposes the request URL, which does not help a visitor.
          'The request could not be completed.';
    const dtoTitle =
      typeof body?.title === 'string' && body.title.trim() ? body.title : this.defaultTitle(error.status);
    const status = typeof body?.statusCode === 'number' ? body.statusCode : error.status;
    const message = error.status === 0 ? 'Cannot reach the API. Check the backend and proxy.' : dtoMessage;

    return {
      status,
      title: dtoTitle,
      message,
      recovery: this.isRejectedLogin(error)
        ? 'Check your email and password, then try again.'
        : this.recovery(status),
    };
  }

  /** Converts a failed call into a toast, an inline notice, and session cleanup on 401. */
  report(error: unknown): ApiErrorInfo {
    const known = typeof error === 'object' && error !== null ? this.reported.get(error) : undefined;
    const info = known ?? this.describe(error);
    // A rejected login says nothing about the current token, so it never ends a session.
    if (info.status === 401 && !known && !this.isRejectedLogin(error)) this.session.clear();
    this.noticeState.set(info);
    // The global error interceptor reports first; a component handling the same
    // HttpErrorResponse still receives the mapped info without a duplicate toast.
    if (!known) {
      if (typeof error === 'object' && error !== null) this.reported.set(error, info);
      if (!this.isExplainedOnPage(error, info)) {
        this.toastService.error(`${info.message} ${info.recovery}`, info.title);
      }
    }
    return info;
  }

  dismiss(): void {
    this.noticeState.set(null);
  }

  /** POST /api/auth/login answers 401 for wrong credentials, not for an expired session. */
  private isRejectedLogin(error: unknown): boolean {
    return (
      error instanceof HttpErrorResponse &&
      error.status === 401 &&
      /\/auth\/login(?:[?#]|$)/.test(error.url ?? '')
    );
  }

  /** The QR check-in and email confirmation pages answer a refusal themselves, with what to do next. */
  private isExplainedOnPage(error: unknown, { status, title }: ApiErrorInfo): boolean {
    return (
      title === EMAIL_NOT_VERIFIED ||
      (error instanceof HttpErrorResponse &&
        status !== 401 &&
        /\/(shiftqr\/\d+\/check-in|auth\/verify-email)$/.test(error.url ?? ''))
    );
  }

  private defaultTitle(status: number): string {
    switch (status) {
      case 0:
        return 'API unreachable';
      case 400:
        return 'Validation failed';
      case 401:
        return 'Sign in required';
      case 403:
        return 'Access denied';
      case 404:
        return 'Not found';
      case 409:
        return 'Conflict';
      default:
        return `Request failed (${status})`;
    }
  }

  private recovery(status: number): string {
    switch (status) {
      case 400:
        return 'Check the details and try again.';
      case 401:
        return this.session.session()
          ? 'Your session was cleared. Sign in again to continue.'
          : 'Sign in to continue.';
      case 403:
        return 'Ask an Admin for access or return to the public site.';
      case 404:
        return 'Return to the list and check the link.';
      case 409:
        return 'Check the latest information before trying again.';
      case 0:
        return 'Check that the backend and proxy are running, then retry.';
      default:
        return 'Try again, or return to the previous page.';
    }
  }
}
