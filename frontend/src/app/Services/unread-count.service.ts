import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Subject, catchError, switchMap } from 'rxjs';
import { ApiClient } from './api-client';

/** F60: the unread badge. Provided by the workspace layout, so it never outlives a session. */
@Injectable()
export class UnreadCountService {
  private readonly api = inject(ApiClient);
  private readonly refresh$ = new Subject<void>();
  private readonly state = signal<number | null>(null);

  /** null until the API answered. */
  readonly count = this.state.asReadonly();

  constructor() {
    this.refresh$
      .pipe(
        // The interceptor already reports a failure; the last known count stays.
        switchMap(() => this.api.getUnreadCount().pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(({ count }) => this.state.set(count));
  }

  refresh(): void {
    this.refresh$.next();
  }
}
