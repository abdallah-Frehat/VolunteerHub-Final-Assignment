import { DatePipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EMPTY, Observable, Subject, catchError, distinctUntilChanged, finalize, map, merge, switchMap, tap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { readRouteId } from '../../Core/query-params';
import { shiftAvailability } from '../../Core/shift-eligibility';
import { EventResponseDto, MyShiftItemDto, ShiftResponseDto, ShiftSignupResponseDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ApiErrorInfo, ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { ConfirmDialogComponent } from '../../Shared/Components/confirm-dialog/confirm-dialog.component';
import { CoverImageComponent } from '../../Shared/Components/cover-image/cover-image.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { ShiftChoiceComponent } from '../../Shared/Components/shift-choice/shift-choice.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';
import { EventNotFoundComponent } from '../event-not-found/event-not-found.component';

interface ShiftError {
  message: string;
  hint: string;
  action: 'request' | 'cancel';
}

/** F36, F39–F42: one event from GET /api/events/{id} with its shifts and the Volunteer's actions. */
@Component({
  selector: 'app-event-details',
  imports: [
    DatePipe,
    RouterLink,
    BadgeComponent,
    ConfirmDialogComponent,
    CoverImageComponent,
    EmptyStateComponent,
    EventNotFoundComponent,
    ShiftChoiceComponent,
    SkeletonListComponent,
  ],
  templateUrl: './event-details.html',
  styleUrl: './event-details.css',
})
export class EventDetailsComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly destroyRef = inject(DestroyRef);

  readonly session = inject(SessionService);

  /** `quiet` keeps the loaded event on screen while its values are read again. */
  private readonly reload$ = new Subject<{ id: number | null; quiet: boolean }>();
  readonly now = signal(Date.now());

  readonly routeId = signal<number | null>(null);
  readonly state = signal<LoadState<EventResponseDto>>({ status: 'loading' });
  readonly notFound = computed(() => {
    const state = this.state();
    return this.routeId() === null || (state.status === 'error' && state.info.status === 404);
  });

  /** The Volunteer's signups from GET /api/me/shifts, so a page refresh keeps their real status. */
  readonly loadSignups$ = new Subject<{ quiet: boolean }>();
  readonly signups = signal<LoadState<readonly ShiftSignupResponseDto[]>>({ status: 'loading' });

  private readonly myShifts = signal<readonly MyShiftItemDto[]>([]);
  /** The API sends the link only with an approved sign-up. */
  readonly groupLink = computed(
    () => this.myShifts().find((item) => item.eventId === this.routeId() && item.groupLink)?.groupLink ?? '',
  );

  readonly shifts = computed(() => {
    const state = this.state();
    if (state.status !== 'ready') return [];
    const signups = this.signups();
    const userId = this.session.isVolunteer() ? this.session.userId() : null;
    const mine =
      signups.status === 'ready' ? signups.data.filter((signup) => signup.userId === userId) : [];
    const errors = this.shiftErrors();
    return state.data.shifts
      .map((shift) => {
        const signup = mine.find((item) => item.shiftId === shift.id) ?? null;
        const error = errors[shift.id];
        return {
          shift,
          signup,
          availability: shiftAvailability(state.data.status, shift, this.now()),
          // A refused request for a shift that already has a signup is a duplicate.
          hint:
            error?.action === 'request' && signup
              ? 'You can request each shift once, even after cancelling. Your current status is shown above.'
              : (error?.hint ?? ''),
        };
      })
      .sort((a, b) => Date.parse(a.shift.startTime) - Date.parse(b.shift.startTime));
  });

  readonly busyShiftId = signal<number | null>(null);
  readonly shiftErrors = signal<Readonly<Record<number, ShiftError>>>({});
  readonly cancelTarget = signal<ShiftSignupResponseDto | null>(null);

  constructor() {
    merge(
      this.route.paramMap.pipe(
        map((params) => readRouteId(params)),
        distinctUntilChanged(),
        map((id) => ({ id, quiet: false })),
      ),
      this.reload$,
    )
      .pipe(
        switchMap(({ id, quiet }) => {
          this.routeId.set(id);
          if (!quiet) this.shiftErrors.set({});
          if (id === null) return EMPTY;
          const request = this.api.getEvent(id);
          return quiet
            ? request.pipe(
                map((data): LoadState<EventResponseDto> => ({ status: 'ready', data })),
                // The last good values stay visible; the interceptor already reported the failure.
                catchError(() => EMPTY),
              )
            : request.pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.state.set(state));

    this.loadSignups$
      .pipe(
        switchMap(({ quiet }) => {
          const request = this.api.getMyShifts().pipe(
            tap((items) => this.myShifts.set(items)),
            map((items) => items.map(toSignup)),
          );
          return quiet
            ? request.pipe(
                map((data): LoadState<readonly ShiftSignupResponseDto[]> => ({ status: 'ready', data })),
                catchError(() => EMPTY),
              )
            : request.pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.signups.set(state));
    if (this.session.isVolunteer()) this.loadSignups$.next({ quiet: false });

    // A shift can start while the page is open, which closes its signup action.
    const timer = setInterval(() => this.now.set(Date.now()), 30_000);
    this.destroyRef.onDestroy(() => clearInterval(timer));
  }

  onRetry(): void {
    this.reload$.next({ id: this.routeId(), quiet: false });
  }

  onRefreshPlaces(): void {
    this.shiftErrors.set({});
    this.refreshQuietly();
  }

  onRequest(shift: ShiftResponseDto): void {
    this.send(shift.id, 'request', this.api.signUpForShift(shift.id));
  }

  onCancelConfirmed(): void {
    const target = this.cancelTarget();
    this.cancelTarget.set(null);
    if (target) this.send(target.shiftId, 'cancel', this.api.cancelSignup(target.id));
  }

  /** Runs one action at a time; the UI changes only from the API response (F40–F42). */
  private send(
    shiftId: number,
    action: ShiftError['action'],
    request: Observable<ShiftSignupResponseDto>,
  ): void {
    if (this.busyShiftId() !== null) return;
    this.busyShiftId.set(shiftId);
    this.shiftErrors.update(({ [shiftId]: _previous, ...others }) => others);
    request
      .pipe(
        finalize(() => this.busyShiftId.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (signup) => {
          this.signups.update((state) =>
            state.status === 'ready'
              ? { status: 'ready', data: [...state.data.filter((item) => item.id !== signup.id), signup] }
              : state,
          );
          this.refreshQuietly();
        },
        error: (error: unknown) => {
          const info = this.errors.report(error);
          this.shiftErrors.update((current) => ({
            ...current,
            [shiftId]: { message: info.message, hint: this.hint(action, info), action },
          }));
          // The refusal can mean the signup changed elsewhere, so read its real status again.
          if (info.status !== 401) this.loadSignups$.next({ quiet: true });
        },
      });
  }

  private refreshQuietly(): void {
    this.reload$.next({ id: this.routeId(), quiet: true });
    if (this.session.isVolunteer()) this.loadSignups$.next({ quiet: true });
  }

  private hint(action: ShiftError['action'], info: ApiErrorInfo): string {
    if (action === 'cancel' && info.status !== 401) return 'Your request was not cancelled.';
    switch (info.status) {
      case 401:
        return 'Sign in again to continue.';
      case 400:
      case 404:
      case 409:
        return 'Nothing was changed. Choose another shift, or refresh to see the current places.';
      default:
        return 'Nothing was changed.';
    }
  }
}

function toSignup(item: MyShiftItemDto): ShiftSignupResponseDto {
  const { shiftSignupId: id, shiftId, userId, status, signedUpAt, decisionReason } = item;
  return { id, shiftId, userId, status, signedUpAt, decisionReason };
}
