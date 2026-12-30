import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { Subject, catchError, combineLatest, of, startWith, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { optionalIntParam, positiveIntParam, stringParam } from '../../Core/query-params';
import { PageResult, SkillResponseDto, VolunteerListItemDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { PagerComponent } from '../../Shared/Components/pager/pager.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/** F55: volunteers with their persisted total hours. The API scopes a Coordinator to their own events. */
@Component({
  selector: 'app-volunteer-directory',
  imports: [DecimalPipe, EmptyStateComponent, PagerComponent, SkeletonListComponent],
  templateUrl: './volunteer-directory.html',
})
export class VolunteerDirectoryComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly session = inject(SessionService);

  readonly search = signal('');
  readonly city = signal('');
  readonly skillId = signal<number | null>(null);
  readonly filtered = computed(
    () => this.search() !== '' || this.city() !== '' || this.skillId() !== null,
  );
  readonly skills = toSignal(
    this.api.getSkills().pipe(catchError(() => of<SkillResponseDto[]>([]))),
    {
      initialValue: [],
    },
  );

  readonly reload$ = new Subject<void>();
  readonly state = signal<LoadState<PageResult<VolunteerListItemDto>>>({ status: 'loading' });

  constructor() {
    combineLatest([this.route.queryParamMap, this.reload$.pipe(startWith(undefined))])
      .pipe(
        switchMap(([params]) => {
          this.search.set(stringParam(params, 'search'));
          this.city.set(stringParam(params, 'city'));
          this.skillId.set(optionalIntParam(params, 'skillId'));
          return this.api
            .getVolunteers({
              search: this.search(),
              city: this.city(),
              skillId: this.skillId(),
              page: positiveIntParam(params, 'page', 1),
              pageSize: 10,
            })
            .pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.state.set(state));
  }

  onFilter(name: 'search' | 'city' | 'skillId', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLSelectElement).value.trim();
    this.setQuery({ [name]: value || null, page: null });
  }

  onPage(page: number): void {
    this.setQuery({ page: page > 1 ? page : null });
  }

  onClear(): void {
    this.setQuery({ search: null, city: null, skillId: null, page: null });
  }

  private setQuery(queryParams: Record<string, string | number | null>): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams,
      queryParamsHandling: 'merge',
    });
  }
}
