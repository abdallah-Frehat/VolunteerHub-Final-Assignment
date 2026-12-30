import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  EMPTY,
  Subject,
  distinctUntilChanged,
  filter,
  finalize,
  map,
  merge,
  of,
  switchMap,
} from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { optionalIntParam } from '../../Core/query-params';
import { ToastService } from '../../Core/Services/toast.service';
import { EventResponseDto, ShiftRosterEntryDto, SignupStatus } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { ManagedEventsService } from '../../Services/managed-events.service';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { ConfirmDialogComponent } from '../../Shared/Components/confirm-dialog/confirm-dialog.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';
import { ShiftQrComponent } from './shift-qr.component';

const CHECK_IN_OPENS = 30 * 60_000;
const EVENTS_SHOWN = 8;

/**
 * F53–F55, as two pages over the same event and shift choice (`mode` in the route data):
 * `qr` shows the QR code of a running shift with manual check-in, `report` shows who attended.
 */
@Component({
  selector: 'app-attendance',
  imports: [
    DatePipe,
    DecimalPipe,
    RouterLink,
    BadgeComponent,
    ConfirmDialogComponent,
    EmptyStateComponent,
    ShiftQrComponent,
    SkeletonListComponent,
  ],
  templateUrl: './attendance.html',
  styleUrl: './attendance.css',
})
export class AttendanceComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  private readonly managed = inject(ManagedEventsService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly mode: 'qr' | 'report' = this.route.snapshot.data['mode'] === 'qr' ? 'qr' : 'report';

  readonly events = toSignal(
    this.managed.load().pipe(
      // Only a published event that has not ended can still take check-ins.
      map((events) =>
        events.filter((event) =>
          this.mode === 'qr'
            ? event.status === 'Published' && Date.parse(event.endDate) > Date.now()
            : event.status === 'Published' || event.status === 'Completed',
        ),
      ),
      // The list arrives latest first; the QR code is needed for the event that comes next.
      map((events) => (this.mode === 'qr' ? events.reverse() : events)),
      toLoadState(this.errors),
    ),
    { requireSync: true },
  );
  readonly eventId = signal<number | null>(null);
  readonly term = signal('');
  readonly matches = computed(() => {
    const state = this.events();
    const term = this.term().trim().toLowerCase();
    return state.status === 'ready'
      ? state.data.filter((event) => event.title.toLowerCase().includes(term))
      : [];
  });
  readonly shown = computed(() => this.matches().slice(0, EVENTS_SHOWN));

  readonly reloadEvent$ = new Subject<void>();
  readonly event = signal<LoadState<EventResponseDto>>({ status: 'loading' });
  private readonly params = toSignal(this.route.queryParamMap, {
    initialValue: this.route.snapshot.queryParamMap,
  });
  readonly shiftId = computed(() => optionalIntParam(this.params(), 'shiftId'));
  readonly shift = computed(() => {
    const state = this.event();
    return state.status === 'ready'
      ? (state.data.shifts.find((shift) => shift.id === this.shiftId()) ?? null)
      : null;
  });

  private readonly now = signal(Date.now());
  /** Mirrors the API: check-in runs from 30 minutes before a shift of a published event to its end. */
  readonly checkIn = computed<'open' | 'early' | 'closed'>(() => {
    const state = this.event();
    const shift = this.shift();
    if (state.status !== 'ready' || state.data.status !== 'Published' || !shift) return 'closed';
    if (this.now() > Date.parse(shift.endTime)) return 'closed';
    return this.now() < Date.parse(shift.startTime) - CHECK_IN_OPENS ? 'early' : 'open';
  });
  readonly opensAt = computed(() => Date.parse(this.shift()?.startTime ?? '') - CHECK_IN_OPENS);

  /** `quiet` keeps the rows on screen while they are read again. */
  readonly reloadRoster$ = new Subject<{ quiet: boolean }>();
  readonly roster = signal<LoadState<ShiftRosterEntryDto[]>>({ status: 'loading' });
  readonly totals = computed(() => {
    const state = this.roster();
    if (state.status !== 'ready') return null;
    const count = (status: SignupStatus) =>
      state.data.filter((row) => row.status === status).length;
    return {
      attended: count('Attended'),
      waiting: count('Approved'),
      noShow: count('NoShow'),
      hours: state.data.reduce((sum, row) => sum + row.hoursCredited, 0),
    };
  });

  readonly confirming = signal<ShiftRosterEntryDto | null>(null);
  readonly busyId = signal<number | null>(null);
  readonly checkInError = signal<{ signupId: number; message: string } | null>(null);

  constructor() {
    merge(
      this.route.queryParamMap.pipe(
        map((params) => optionalIntParam(params, 'eventId')),
        distinctUntilChanged(),
        map((eventId) => {
          this.eventId.set(eventId);
        }),
      ),
      this.reloadEvent$,
    )
      .pipe(
        switchMap(() => {
          const eventId = this.eventId();
          return eventId === null
            ? EMPTY
            : this.api.getEvent(eventId).pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.event.set(state));

    this.reloadRoster$
      .pipe(
        switchMap(({ quiet }) => {
          const shift = this.shift();
          if (!shift) return of<LoadState<ShiftRosterEntryDto[]>>({ status: 'loading' });
          return this.api.getShiftRoster(shift.id).pipe(
            toLoadState(this.errors),
            filter((state) => !quiet || state.status !== 'loading'),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.roster.set(state));

    // Check-in can open or close while the page is on screen.
    const timer = setInterval(() => this.now.set(Date.now()), 10_000);
    this.destroyRef.onDestroy(() => clearInterval(timer));

    const shownShiftId = computed(() => this.shift()?.id ?? null);
    effect(() => {
      shownShiftId();
      untracked(() => this.reloadRoster$.next({ quiet: false }));
    });
  }

  onShift(event: Event): void {
    const shiftId = (event.target as HTMLSelectElement).value || null;
    this.checkInError.set(null);
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { eventId: this.eventId(), shiftId },
    });
  }

  onCheckIn(): void {
    const row = this.confirming();
    this.confirming.set(null);
    if (!row || this.busyId() !== null) return;
    const { signupId, volunteerId, shiftId, fullName } = row;
    this.busyId.set(signupId);
    this.checkInError.set(null);
    this.api
      .manualCheckIn(shiftId, { volunteerId })
      .pipe(
        finalize(() => this.busyId.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (result) => {
          this.toast.success(result.message, fullName);
          this.reloadRoster$.next({ quiet: true });
        },
        error: (error: unknown) => {
          const info = this.errors.report(error);
          this.checkInError.set({ signupId, message: info.message });
          // A refusal can mean the volunteer has just scanned the code.
          if (info.status !== 401) this.reloadRoster$.next({ quiet: true });
        },
      });
  }
}
