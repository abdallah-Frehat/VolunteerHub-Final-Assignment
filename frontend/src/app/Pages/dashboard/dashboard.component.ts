import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { Observable, Subject, startWith, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { DashboardKpisDto, EventAttendanceDto, MonthlyHoursPointDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { HoursChartComponent } from '../../Shared/Components/hours-chart/hours-chart.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';
import { VolunteerOverviewComponent } from './volunteer-overview/volunteer-overview.component';

/** F45–F47: KPIs and charts for event staff. The API scopes a Coordinator to their own events. */
@Component({
  selector: 'app-dashboard',
  imports: [
    DecimalPipe,
    RouterLink,
    EmptyStateComponent,
    HoursChartComponent,
    SkeletonListComponent,
    VolunteerOverviewComponent,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css',
})
export class DashboardComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly router = inject(Router);
  readonly session = inject(SessionService);

  /** The dashboard endpoints answer 403 to a Volunteer, so nothing is requested for one. */
  readonly isStaff = this.session.isEventStaff();

  readonly retryKpis$ = new Subject<void>();
  readonly retryHours$ = new Subject<void>();
  readonly retryAttendance$ = new Subject<void>();

  readonly kpis = this.section<DashboardKpisDto>(this.retryKpis$, () =>
    this.api.getDashboardKpis(),
  );
  readonly hours = this.section<MonthlyHoursPointDto[]>(this.retryHours$, () =>
    this.api.getHoursPerMonth(),
  );
  readonly attendance = this.section<EventAttendanceDto[]>(this.retryAttendance$, () =>
    this.api.getAttendancePerEvent(),
  );

  readonly events = computed(() => {
    const state = this.attendance();
    if (state.status !== 'ready') return [];
    const highest = Math.max(...state.data.map((row) => row.totalSignups), 1);
    const share = (value: number) => (value / highest) * 100;
    return state.data.map((row) => ({
      ...row,
      attendedShare: share(row.attended),
      noShowShare: share(row.noShow),
      // Pending, approved, rejected and cancelled sign-ups: part of the total, not an outcome yet.
      restShare: share(Math.max(0, row.totalSignups - row.attended - row.noShow)),
    }));
  });

  logout(): void {
    this.api.logout().subscribe({ next: () => undefined, error: () => undefined });
    this.session.clear();
    void this.router.navigateByUrl('/auth/login');
  }

  private section<T>(retry$: Subject<void>, request: () => Observable<T>) {
    const state = signal<LoadState<T>>({ status: 'loading' });
    if (this.isStaff) {
      retry$
        .pipe(
          startWith(undefined),
          switchMap(() => request().pipe(toLoadState<T>(this.errors))),
          takeUntilDestroyed(),
        )
        .subscribe((next) => state.set(next));
    }
    return state.asReadonly();
  }
}
