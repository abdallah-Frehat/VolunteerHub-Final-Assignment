import { DatePipe, NgClass } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Params, Router, RouterLink } from '@angular/router';
import { EMPTY, Subject, catchError, finalize, map, startWith, switchMap } from 'rxjs';
import { addDays, dayKey, fromDayKey, startOfDay, startOfWeek } from '../../Core/calendar';
import { LoadState, toLoadState } from '../../Core/load-state';
import { isCancellable } from '../../Core/shift-eligibility';
import { MyShiftItemDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { ConfirmDialogShellComponent } from '../../Shared/Components/confirm-dialog-shell/confirm-dialog-shell.component';
import { ConfirmDialogComponent } from '../../Shared/Components/confirm-dialog/confirm-dialog.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

const CHECK_IN_OPENS = 30 * 60_000;
/** A longer period shows only the weeks from its first to its last shift. */
const LONGEST_DAYS = 42;

type CalendarView = 'month' | 'week' | 'period';

/** F42 / F43: every signup of the Volunteer from GET /api/me/shifts, in a calendar. */
@Component({
  selector: 'app-my-shifts',
  imports: [
    DatePipe,
    NgClass,
    RouterLink,
    BadgeComponent,
    ConfirmDialogComponent,
    ConfirmDialogShellComponent,
    EmptyStateComponent,
    SkeletonListComponent,
  ],
  templateUrl: './my-shifts.html',
  styleUrl: './my-shifts.css',
})
export class MyShiftsComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  /** `quiet` keeps the loaded calendar on screen while it is read again. */
  private readonly reload$ = new Subject<{ quiet: boolean }>();
  readonly now = signal(Date.now());

  readonly state = signal<LoadState<MyShiftItemDto[]>>({ status: 'loading' });
  private readonly items = computed(() => {
    const state = this.state();
    return state.status === 'ready' ? state.data : [];
  });

  /** The next shift that still counts, which is also where the calendar opens. */
  readonly next = computed(
    () =>
      this.items()
        .filter((item) => isActive(item) && Date.parse(item.shiftEndTime) > this.now())
        .sort(byStart)[0] ?? null,
  );

  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  readonly filtered = computed(() => this.params().keys.length > 0);
  readonly view = computed<CalendarView>(() => {
    const view = this.params().get('view');
    return view === 'week' || view === 'period' ? view : 'month';
  });
  /** The day whose month or week is shown. Without a choice, the calendar opens at the next shift. */
  readonly date = computed(() => {
    const latest = [...this.items()].sort(byStart).at(-1);
    return startOfDay(
      fromDayKey(this.params().get('date') ?? '') ??
        this.next()?.shiftStartTime ??
        latest?.shiftStartTime ??
        this.now(),
    );
  });
  readonly dateKey = computed(() => dayKey(this.date()));
  readonly from = computed(() => fromDayKey(this.params().get('from') ?? ''));
  readonly to = computed(() => fromDayKey(this.params().get('to') ?? ''));
  readonly fromKey = computed(() => (this.from() ? dayKey(this.from()!) : ''));
  readonly toKey = computed(() => (this.to() ? dayKey(this.to()!) : ''));
  readonly invalidPeriod = computed(
    () => this.view() === 'period' && !!this.from() && !!this.to() && this.from()! > this.to()!,
  );

  /** First and last day shown; days around them only complete their weeks. */
  readonly range = computed<{ first: Date; last: Date }>(() => {
    const date = this.date();
    if (this.view() === 'month') {
      const first = new Date(date.getFullYear(), date.getMonth(), 1);
      return { first, last: new Date(date.getFullYear(), date.getMonth() + 1, 0) };
    }
    if (this.view() === 'week') return { first: startOfWeek(date), last: addDays(startOfWeek(date), 6) };

    const from = this.from();
    const to = this.to();
    if (from && to && addDays(from, LONGEST_DAYS) > to) return { first: from, last: to };
    const inside = this.items()
      .map((item) => startOfDay(item.shiftStartTime))
      .filter((day) => (!from || day >= from) && (!to || day <= to))
      .sort((a, b) => a.getTime() - b.getTime());
    const first = inside[0] ?? from ?? to ?? date;
    return { first, last: inside.at(-1) ?? first };
  });

  readonly days = computed(() => {
    if (this.invalidPeriod()) return [];
    const { first, last } = this.range();
    const byDay = new Map<string, MyShiftItemDto[]>();
    for (const item of [...this.items()].sort(byStart)) {
      const key = dayKey(item.shiftStartTime);
      byDay.set(key, [...(byDay.get(key) ?? []), item]);
    }
    const days = [];
    const end = addDays(startOfWeek(last), 7);
    for (let date = startOfWeek(first); date < end; date = addDays(date, 1)) {
      const key = dayKey(date);
      const outside = date < first || date > last;
      days.push({ date, key, outside, today: key === dayKey(this.now()), items: outside ? [] : (byDay.get(key) ?? []) });
    }
    return days;
  });
  readonly count = computed(() => this.days().reduce((sum, day) => sum + day.items.length, 0));

  private readonly openId = signal<number | null>(null);
  /** The chosen shift, always as last read from the API. */
  readonly opened = computed(() => {
    const item = this.items().find((row) => row.shiftSignupId === this.openId());
    if (!item) return null;
    const start = Date.parse(item.shiftStartTime);
    return {
      item,
      cancellable: isCancellable(item.status, item.shiftStartTime, this.now()),
      checkIn:
        item.status === 'Approved' &&
        this.now() >= start - CHECK_IN_OPENS &&
        this.now() <= Date.parse(item.shiftEndTime),
    };
  });

  readonly busyId = signal<number | null>(null);
  readonly cancelTargetId = signal<number | null>(null);
  readonly cancelError = signal<{ signupId: number; message: string } | null>(null);

  constructor() {
    this.reload$
      .pipe(
        startWith({ quiet: false }),
        switchMap(({ quiet }) => {
          const request = this.api.getMyShifts();
          return quiet
            ? request.pipe(
                map((data): LoadState<MyShiftItemDto[]> => ({ status: 'ready', data })),
                // The calendar stays visible; the interceptor already reported the failure.
                catchError(() => EMPTY),
              )
            : request.pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        this.now.set(Date.now());
        this.state.set(state);
      });

    // Check-in can open while the calendar is on screen.
    const timer = setInterval(() => this.now.set(Date.now()), 30_000);
    this.destroyRef.onDestroy(() => clearInterval(timer));
  }

  onView(event: Event): void {
    const view = (event.target as HTMLSelectElement).value as CalendarView;
    const { first, last } = this.range();
    this.show(
      view === 'period'
        ? { view, from: dayKey(first), to: dayKey(last) }
        : { view: view === 'month' ? null : view, date: dayKey(this.view() === 'period' ? first : this.date()) },
    );
  }

  onDate(name: 'date' | 'from' | 'to', event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.show({ ...this.route.snapshot.queryParams, [name]: value || null });
  }

  /** Moves one month or one week. */
  onMove(step: number): void {
    const date = this.date();
    const moved =
      this.view() === 'week'
        ? addDays(date, step * 7)
        : new Date(date.getFullYear(), date.getMonth() + step, 1);
    this.show({ view: this.params().get('view'), date: dayKey(moved) });
  }

  onToday(): void {
    this.show({ view: this.params().get('view'), date: dayKey(this.now()) });
  }

  onClear(): void {
    this.show({});
  }

  private show(queryParams: Params): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams });
  }

  onOpen(item: MyShiftItemDto): void {
    this.cancelError.set(null);
    this.openId.set(item.shiftSignupId);
  }

  onClose(): void {
    this.openId.set(null);
    this.cancelError.set(null);
  }

  onRetry(): void {
    this.reload$.next({ quiet: false });
  }

  onCancelConfirmed(): void {
    const signupId = this.cancelTargetId();
    this.cancelTargetId.set(null);
    if (signupId === null || this.busyId() !== null) return;
    this.busyId.set(signupId);
    this.cancelError.set(null);
    this.api
      .cancelSignup(signupId)
      .pipe(
        finalize(() => this.busyId.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ status, decisionReason }) => {
          // Show the returned status at once, then read the list again for the new place counts.
          this.state.update((state) =>
            state.status === 'ready'
              ? {
                  status: 'ready',
                  data: state.data.map((item) =>
                    item.shiftSignupId === signupId ? { ...item, status, decisionReason } : item,
                  ),
                }
              : state,
          );
          this.reload$.next({ quiet: true });
        },
        error: (error: unknown) => {
          const info = this.errors.report(error);
          this.cancelError.set({ signupId, message: info.message });
          // The refusal can mean a coordinator already changed the status.
          if (info.status !== 401) this.reload$.next({ quiet: true });
        },
      });
  }
}

const isActive = (item: MyShiftItemDto) => item.status === 'Pending' || item.status === 'Approved';
const byStart = (a: MyShiftItemDto, b: MyShiftItemDto) =>
  Date.parse(a.shiftStartTime) - Date.parse(b.shiftStartTime);
