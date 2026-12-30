import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, filter, map, merge, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { positiveIntParam, stringParam } from '../../Core/query-params';
import { EventResponseDto, EventStatus, PageResult } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { EventActionsComponent } from '../../Shared/Components/event-actions/event-actions.component';
import { PagerComponent } from '../../Shared/Components/pager/pager.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/** F48 / F49: the events the staff member manages, with URL filters and event actions. */
@Component({
  selector: 'app-manage-events',
  imports: [
    DatePipe,
    RouterLink,
    BadgeComponent,
    EmptyStateComponent,
    EventActionsComponent,
    PagerComponent,
    SkeletonListComponent,
  ],
  templateUrl: './manage-events.html',
})
export class ManageEventsComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly session = inject(SessionService);

  readonly pageSize = 10;
  /** `quiet` keeps the loaded rows on screen while they are read again. */
  readonly reload$ = new Subject<{ quiet: boolean }>();

  readonly statuses: readonly EventStatus[] = ['Draft', 'Published', 'Completed', 'Cancelled'];

  private readonly params = toSignal(this.route.queryParamMap, {
    initialValue: this.route.snapshot.queryParamMap,
  });
  readonly search = computed(() => stringParam(this.params(), 'search'));
  readonly status = computed(
    () => this.statuses.find((status) => status === stringParam(this.params(), 'status')) ?? '',
  );
  readonly page = computed(() => positiveIntParam(this.params(), 'page', 1));
  readonly filtered = computed(() => this.search() !== '' || this.status() !== '');

  readonly state = signal<LoadState<PageResult<EventResponseDto>>>({ status: 'loading' });

  constructor() {
    merge(this.route.queryParamMap.pipe(map(() => ({ quiet: false }))), this.reload$)
      .pipe(
        switchMap(({ quiet }) =>
          this.api
            .getEvents({
              mine: true,
              status: this.status() || undefined,
              search: this.search(),
              page: this.page(),
              pageSize: this.pageSize,
              sortBy: 'startDate',
              sortDir: 'desc',
            })
            .pipe(
              toLoadState(this.errors),
              filter((state) => !quiet || state.status !== 'loading'),
            ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((state) => {
        // Deleting the last row of a page, or an old link, must not leave an empty page behind.
        if (state.status === 'ready' && !state.data.items.length && this.page() > 1) {
          this.onPage(Math.min(this.page() - 1, Math.ceil(state.data.total / this.pageSize)));
          return;
        }
        this.state.set(state);
      });
  }

  onFilter(name: 'search' | 'status', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLSelectElement).value.trim();
    this.setQuery({ [name]: value || null, page: null });
  }

  onPage(page: number): void {
    this.setQuery({ page: page > 1 ? page : null });
  }

  onClear(): void {
    this.setQuery({ search: null, status: null, page: null });
  }

  private setQuery(queryParams: Record<string, string | number | null>): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams,
      queryParamsHandling: 'merge',
    });
  }
}
