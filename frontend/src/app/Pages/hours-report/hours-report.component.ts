import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { EMPTY, Subject, map, merge, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { dateParam } from '../../Core/query-params';
import { buildXlsx } from '../../Core/xlsx';
import { VolunteerHoursReportRowDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/** The rows together with the dates they were requested for, so an export never mixes the two. */
interface HoursReport {
  from: string;
  to: string;
  rows: VolunteerHoursReportRowDto[];
}

/** F56: credited hours per volunteer for a date range, exported to Excel in the browser. */
@Component({
  selector: 'app-hours-report',
  imports: [DecimalPipe, EmptyStateComponent, SkeletonListComponent],
  templateUrl: './hours-report.html',
})
export class HoursReportComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly session = inject(SessionService);

  readonly from = signal('');
  readonly to = signal('');
  readonly invalidRange = computed(() => this.from() > this.to());

  readonly reload$ = new Subject<void>();
  readonly state = signal<LoadState<HoursReport>>({ status: 'loading' });
  readonly report = computed(() => {
    const state = this.state();
    return state.status === 'ready' && !this.invalidRange() ? state.data : null;
  });
  readonly totalHours = computed(
    // Hours have two decimals; adding them as whole hundredths avoids 0.30000000000000004.
    () =>
      (this.report()?.rows ?? []).reduce((sum, row) => sum + Math.round(row.totalHours * 100), 0) /
      100,
  );

  constructor() {
    merge(
      this.route.queryParamMap.pipe(
        map((params) => {
          // Without dates in the URL: the current month. The API uses UTC days.
          const today = new Date().toISOString().slice(0, 10);
          this.from.set(dateParam(params, 'from') || `${today.slice(0, 8)}01`);
          this.to.set(dateParam(params, 'to') || today);
        }),
      ),
      this.reload$,
    )
      .pipe(
        switchMap(() => {
          if (this.invalidRange()) return EMPTY;
          const [from, to] = [this.from(), this.to()];
          return this.api.getVolunteerHoursReport(from, to).pipe(
            map((rows): HoursReport => ({ from, to, rows })),
            toLoadState(this.errors),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.state.set(state));
  }

  onDate(name: 'from' | 'to', event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { from: this.from(), to: this.to(), [name]: value || null },
    });
  }

  onExport(): void {
    const report = this.report();
    if (!report?.rows.length) return;
    const file = buildXlsx('Volunteer hours', [
      ['Volunteer hours'],
      ['From', report.from],
      ['To', report.to],
      [],
      ['Volunteer ID', 'Name', 'Email', 'Shifts attended', 'Total hours'],
      ...report.rows.map((row) => [
        row.volunteerId,
        row.fullName,
        row.email,
        row.shiftsAttended,
        row.totalHours,
      ]),
      ['Total', '', '', '', this.totalHours()],
    ]);
    const url = URL.createObjectURL(file);
    const link = document.createElement('a');
    link.href = url;
    link.download = `volunteer-hours_${report.from}_${report.to}.xlsx`;
    link.click();
    // Revoking at once can stop the download in some browsers.
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
  }
}
