import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Subject, forkJoin, startWith, switchMap } from 'rxjs';
import { dayKey, startOfDay } from '../../../Core/calendar';
import { LoadState, toLoadState } from '../../../Core/load-state';
import {
  MonthlyHoursPointDto,
  MyShiftItemDto,
  VolunteerHoursHistoryResponseDto,
} from '../../../Models';
import { ApiClient } from '../../../Services/api-client';
import { ErrorService } from '../../../Services/error.service';
import { BadgeComponent } from '../../../Shared/Components/badge/badge.component';
import { EmptyStateComponent } from '../../../Shared/Components/empty-state/empty-state.component';
import { HoursChartComponent } from '../../../Shared/Components/hours-chart/hours-chart.component';
import { SkeletonListComponent } from '../../../Shared/Components/skeleton-list/skeleton-list.component';

const MONTHS_SHOWN = 6;
const LATER_SHOWN = 4;
const CHECK_IN_OPENS = 30 * 60_000;

interface VolunteerData {
  shifts: MyShiftItemDto[];
  history: VolunteerHoursHistoryResponseDto;
}

/** The Volunteer's own figures, all derived from GET /api/me/shifts and /api/volunteers/me/history. */
@Component({
  selector: 'app-volunteer-overview',
  imports: [
    DatePipe,
    DecimalPipe,
    RouterLink,
    BadgeComponent,
    EmptyStateComponent,
    HoursChartComponent,
    SkeletonListComponent,
  ],
  templateUrl: './volunteer-overview.html',
  styleUrls: ['../dashboard.css', './volunteer-overview.css'],
})
export class VolunteerOverviewComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly now = signal(Date.now());

  readonly retry$ = new Subject<void>();
  readonly state = signal<LoadState<VolunteerData>>({ status: 'loading' });

  readonly figures = computed(() => {
    const state = this.state();
    if (state.status !== 'ready') return null;
    const { shifts, history } = state.data;
    const noShows = shifts.filter((item) => item.status === 'NoShow').length;
    const finished = history.attendedShiftsCount + noShows;
    const months = this.hoursPerMonth(history);
    return {
      totalHours: history.totalCreditedHours,
      attended: history.attendedShiftsCount,
      hoursThisMonth: months[months.length - 1].hours,
      rate: finished ? (history.attendedShiftsCount / finished) * 100 : null,
      finished,
      pending: this.upcoming().filter((item) => item.status === 'Pending').length,
      months,
    };
  });

  private readonly upcoming = computed(() => {
    const state = this.state();
    if (state.status !== 'ready') return [];
    return state.data.shifts
      .filter(
        (item) =>
          (item.status === 'Approved' || item.status === 'Pending') &&
          Date.parse(item.shiftEndTime) > this.now(),
      )
      .sort((a, b) => Date.parse(a.shiftStartTime) - Date.parse(b.shiftStartTime));
  });

  /** The next approved shift. A request that may still be refused only counts when there is none. */
  readonly next = computed(() => {
    const item = this.upcoming().find((row) => row.status === 'Approved') ?? this.upcoming()[0];
    if (!item) return null;
    const start = Date.parse(item.shiftStartTime);
    return {
      item,
      when: this.when(start),
      checkIn: item.status === 'Approved' && this.now() >= start - CHECK_IN_OPENS,
    };
  });
  readonly later = computed(() =>
    this.upcoming()
      .filter((item) => item !== this.next()?.item)
      .slice(0, LATER_SHOWN),
  );

  constructor() {
    this.retry$
      .pipe(
        startWith(undefined),
        switchMap(() =>
          forkJoin({
            shifts: this.api.getMyShifts(),
            history: this.api.getMyHoursHistory(),
          }).pipe(toLoadState<VolunteerData>(this.errors)),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        this.now.set(Date.now());
        this.state.set(state);
      });

    // Check-in can open while the page is on screen.
    const timer = setInterval(() => this.now.set(Date.now()), 30_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  private when(start: number): string {
    if (start <= this.now()) return 'Now';
    const days = Math.round(
      (startOfDay(start).getTime() - startOfDay(this.now()).getTime()) / 86_400_000,
    );
    return days === 0 ? 'Today' : days === 1 ? 'Tomorrow' : `In ${days} days`;
  }

  private hoursPerMonth(history: VolunteerHoursHistoryResponseDto): MonthlyHoursPointDto[] {
    const today = new Date(this.now());
    return Array.from({ length: MONTHS_SHOWN }, (_, index) => {
      const month = dayKey(
        new Date(today.getFullYear(), today.getMonth() - (MONTHS_SHOWN - 1 - index), 1),
      ).slice(0, 7);
      const hours = history.attendedShifts
        .filter((item) => dayKey(item.checkInTime ?? item.shiftStartTime).startsWith(month))
        .reduce((sum, item) => sum + item.hoursCredited, 0);
      return { month, hours };
    });
  }
}
