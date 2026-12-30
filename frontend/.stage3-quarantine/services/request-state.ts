import { HttpErrorResponse } from '@angular/common/http';
import { DestroyRef, inject, signal } from '@angular/core';
import { Observable, Subscription, finalize } from 'rxjs';
import { Notices } from './notices';

export function errorMessage(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return error instanceof Error ? error.message : 'Unexpected error. Please try again.';
  if (error.status === 0) return 'Cannot reach the API. Check that the backend and frontend proxy are running.';
  const body = error.error as Record<string, unknown> | null;
  if (body && typeof body === 'object') {
    if (typeof body['message'] === 'string') return body['message'];
    if (typeof body['title'] === 'string') return body['title'];
  }
  return `Request failed (${error.status}). Please try again.`;
}

export function requestState<T>(initial: T) {
  const destroy = inject(DestroyRef);
  const data = signal(initial);
  const busy = signal(false);
  const error = signal('');
  let subscription: Subscription | undefined;
  destroy.onDestroy(() => subscription?.unsubscribe());
  function load(source: Observable<T>, done?: (value: T) => void) {
    subscription?.unsubscribe(); busy.set(true); error.set('');
    subscription = source.pipe(finalize(() => busy.set(false))).subscribe({ next: value => { data.set(value); done?.(value); }, error: reason => error.set(errorMessage(reason)) });
  }
  return { data, busy, error, load };
}

export function actionState() {
  const destroy = inject(DestroyRef);
  const notices = inject(Notices);
  const busy = signal(false);
  const error = signal('');
  let subscription: Subscription | undefined;
  destroy.onDestroy(() => subscription?.unsubscribe());
  function run<T>(source: Observable<T>, done: (value: T) => void = () => {}, success = '') {
    if (busy()) return;
    busy.set(true); error.set('');
    subscription = source.pipe(finalize(() => busy.set(false))).subscribe({
      next: value => { done(value); if (success) notices.show(success); },
      error: reason => { const message = errorMessage(reason); error.set(message); notices.show(message, 'error'); },
    });
  }
  return { busy, error, run };
}
