import { DatePipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { EMPTY, Observable, Subject, filter, finalize, map, merge, startWith, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { optionalIntParam, positiveIntParam } from '../../Core/query-params';
import { ToastService } from '../../Core/Services/toast.service';
import {
  EventWithPendingSignupsDto,
  PageResult,
  ShiftSignupResponseDto,
  SignupRequestDto,
} from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { ConfirmDialogShellComponent } from '../../Shared/Components/confirm-dialog-shell/confirm-dialog-shell.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { PagerComponent } from '../../Shared/Components/pager/pager.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/**
 * F51 / F52: the published events that wait for a decision, the requests of one of them, or every
 * request of every managed event. The URL holds the choice: nothing, `eventId`, or `show=all`.
 */
@Component({
  selector: 'app-signup-queue',
  imports: [
    DatePipe,
    RouterLink,
    BadgeComponent,
    ConfirmDialogShellComponent,
    EmptyStateComponent,
    PagerComponent,
    SkeletonListComponent,
  ],
  templateUrl: './signup-queue.html',
  styleUrl: './signup-queue.css',
})
export class SignupQueueComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly pageSize = 20;
  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  readonly eventId = computed(() => optionalIntParam(this.params(), 'eventId'));
  readonly showAll = computed(
    () => this.eventId() === null && this.params().get('show') === 'all',
  );
  readonly page = computed(() => positiveIntParam(this.params(), 'page', 1));

  /** `quiet` keeps what is on screen while it is read again. */
  readonly reload$ = new Subject<{ quiet: boolean }>();
  readonly events = signal<LoadState<EventWithPendingSignupsDto[]>>({ status: 'loading' });
  readonly requests = signal<LoadState<PageResult<SignupRequestDto>>>({ status: 'loading' });
  /** The title stays after the last request of the event is decided. */
  readonly eventTitle = signal('');

  readonly busyId = signal<number | null>(null);
  readonly rowError = signal<{ signupId: number; message: string } | null>(null);
  readonly rejecting = signal<SignupRequestDto | null>(null);
  /** Decisions as the API returned them, newest first. */
  readonly decided = signal<SignupRequestDto[]>([]);

  constructor() {
    this.reload$
      .pipe(
        startWith({ quiet: false }),
        switchMap(({ quiet }) =>
          this.api.getEventsWithPendingSignups().pipe(
            toLoadState(this.errors),
            filter((state) => !quiet || state.status === 'ready'),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        this.events.set(state);
        this.rememberTitle();
      });

    merge(
      this.route.queryParamMap.pipe(
        map(() => {
          this.rowError.set(null);
          this.rejecting.set(null);
          this.decided.set([]);
          this.eventTitle.set('');
          this.rememberTitle();
          return { quiet: false };
        }),
      ),
      this.reload$,
    )
      .pipe(
        switchMap(({ quiet }) => {
          const eventId = this.eventId();
          if (eventId === null && !this.showAll()) return EMPTY;
          return this.api
            .getSignupRequests({
              ...(eventId === null ? {} : { eventId, status: 'Pending' }),
              page: this.page(),
              pageSize: this.pageSize,
            })
            .pipe(
              toLoadState(this.errors),
              filter((state) => !quiet || state.status === 'ready'),
            );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        // Deciding the last request of a page must not leave an empty page behind.
        if (state.status === 'ready' && !state.data.items.length && this.page() > 1) {
          this.onPage(this.page() - 1);
          return;
        }
        this.requests.set(state);
        this.rememberTitle();
      });
  }

  onPage(page: number): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { page: page > 1 ? page : null },
      queryParamsHandling: 'merge',
    });
  }

  canDecide(row: SignupRequestDto): boolean {
    return row.status === 'Pending' && row.eventStatus === 'Published';
  }

  onApprove(row: SignupRequestDto): void {
    this.decide(row, this.api.approveSignup(row.signupId));
  }

  onReject(reason: string): void {
    const row = this.rejecting();
    this.rejecting.set(null);
    if (row) {
      this.decide(row, this.api.rejectSignup(row.signupId, { reason: reason.trim() || null }));
    }
  }

  private decide(row: SignupRequestDto, request: Observable<ShiftSignupResponseDto>): void {
    if (this.busyId() !== null) return;
    const eventId = this.eventId();
    this.busyId.set(row.signupId);
    this.rowError.set(null);
    request
      .pipe(
        finalize(() => this.busyId.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ status, decisionReason }) => {
          this.toast.success(`${row.volunteerName}: ${status.toLowerCase()}.`, 'Request updated');
          // The staff member may have opened another event while the request was running.
          if (eventId !== null && eventId === this.eventId()) {
            this.decided.update((rows) => [{ ...row, status, decisionReason }, ...rows]);
          }
          this.reload$.next({ quiet: true });
        },
        error: (error: unknown) => {
          const info = this.errors.report(error);
          this.rowError.set({ signupId: row.signupId, message: info.message });
          // A refusal can mean someone else already decided, or the shift just filled up.
          if (info.status !== 401) this.reload$.next({ quiet: true });
        },
      });
  }

  private rememberTitle(): void {
    const eventId = this.eventId();
    const events = this.events();
    const requests = this.requests();
    const title =
      (events.status === 'ready' && events.data.find((item) => item.eventId === eventId)?.eventTitle) ||
      (requests.status === 'ready' &&
        requests.data.items.find((item) => item.eventId === eventId)?.eventTitle);
    if (title) this.eventTitle.set(title);
  }
}
