import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import {
  BehaviorSubject,
  EMPTY,
  catchError,
  combineLatest,
  debounceTime,
  expand,
  map,
  merge,
  of,
  switchMap,
  tap,
} from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import {
  DEFAULT_EVENT_QUERY,
  EventQueryState,
  readEventQueryState,
  toBackendEventQuery,
  toQueryParams,
} from '../../Core/query-params';
import { EventQuery, EventResponseDto, EventSkillDto, PageResult, SortDirection } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { EventCardComponent } from '../../Shared/Components/event-card/event-card.component';
import { PagerComponent } from '../../Shared/Components/pager/pager.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/** The sort keys EventRepository.ApplySorting understands. */
const SORT_OPTIONS = [
  { value: 'startDate:asc', label: 'Soonest first' },
  { value: 'startDate:desc', label: 'Latest first' },
  { value: 'newest:desc', label: 'Recently added' },
  { value: 'newest:asc', label: 'Oldest listings' },
];
const PAGE_SIZES = [10, 20, 50];
/** The largest page GET /api/events returns. */
const LARGEST_PAGE = 50;

/** Ignores hand-edited URL dates that the API could not parse. */
function validDate(value: string): string {
  return /^\d{4}-\d{2}-\d{2}$/.test(value) && Number.isFinite(Date.parse(value)) ? value : '';
}

/** F35: public discovery. The URL is the only filter state and every change calls GET /api/events. */
@Component({
  selector: 'app-events',
  imports: [
    ReactiveFormsModule,
    EventCardComponent,
    EmptyStateComponent,
    PagerComponent,
    SkeletonListComponent,
  ],
  templateUrl: './events.html',
  styleUrl: './events.css',
})
export class EventsComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly fb = inject(FormBuilder);
  private readonly refresh$ = new BehaviorSubject<void>(undefined);

  readonly session = inject(SessionService);
  readonly sortOptions = SORT_OPTIONS;

  private readonly query$ = this.route.queryParamMap.pipe(
    map((params) => {
      const state = readEventQueryState(params);
      return { ...state, fromDate: validDate(state.fromDate), toDate: validDate(state.toDate) };
    }),
  );
  readonly query = toSignal(this.query$, { requireSync: true });

  readonly form = this.fb.nonNullable.group({
    search: [''],
    city: [''],
    skillId: [''],
    fromDate: [''],
    toDate: [''],
    sort: [SORT_OPTIONS[0].value],
    pageSize: [String(DEFAULT_EVENT_QUERY.pageSize)],
  });

  readonly state = toSignal(
    combineLatest([this.query$, this.refresh$]).pipe(
      switchMap(([query]) =>
        this.api.getEvents(this.toRequest(query)).pipe(
          tap((result) => this.remember(result.items)),
          toLoadState(this.errors),
        ),
      ),
    ),
    { initialValue: { status: 'loading' } as LoadState<PageResult<EventResponseDto>> },
  );

  /**
   * GET /api/skills needs a signed-in user, so anonymous visitors can only choose from skills
   * that appeared on events already returned by the API (see the public-skills gap).
   */
  private readonly knownSkills = signal<ReadonlyMap<number, string>>(new Map());
  readonly skills = computed<EventSkillDto[]>(() => {
    const known = new Map(this.knownSkills());
    const selected = this.query().skillId;
    if (selected !== null && !known.has(selected)) known.set(selected, `Skill #${selected}`);
    return [...known]
      .map(([id, name]) => ({ id, name }))
      .sort((a, b) => a.name.localeCompare(b.name));
  });

  /** Every city that has an event this visitor can see, by lower-case name. */
  private readonly knownCities = signal<ReadonlyMap<string, string>>(new Map());
  readonly cities = computed(() => {
    const known = new Map(this.knownCities());
    const selected = this.query().city;
    const key = selected.toLowerCase();
    if (selected && !known.has(key)) known.set(key, selected);
    return [...known]
      // A shared link may spell the city differently; the option keeps matching the control.
      .map(([id, name]) => ({ name, value: id === key ? selected : name }))
      .sort((a, b) => a.name.localeCompare(b.name));
  });
  readonly pageSizes = computed(() =>
    [...new Set([...PAGE_SIZES, this.query().pageSize])].sort((a, b) => a - b),
  );
  readonly hasFilters = computed(() => {
    const { search, city, skillId, fromDate, toDate } = this.query();
    return Boolean(search || city || skillId || fromDate || toDate);
  });
  readonly datesReversed = computed(() => {
    const { fromDate, toDate } = this.query();
    return Boolean(fromDate && toDate && fromDate > toDate);
  });

  constructor() {
    // Back, forward and shared links update the controls without triggering another write.
    effect(() => {
      const query = this.query();
      untracked(() => this.syncForm(query));
    });

    const { search, city, skillId, fromDate, toDate, sort, pageSize } = this.form.controls;
    // Typing replaces the current history entry; choosing a value adds one.
    search.valueChanges
      .pipe(debounceTime(300), takeUntilDestroyed())
      .subscribe(() => this.applyForm(true));
    merge(
      city.valueChanges,
      skillId.valueChanges,
      fromDate.valueChanges,
      toDate.valueChanges,
      sort.valueChanges,
      pageSize.valueChanges,
    )
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.applyForm(false));

    // No endpoint lists the cities, so they are collected from the events, usually in one request.
    this.api
      .getEvents({ page: 1, pageSize: LARGEST_PAGE })
      .pipe(
        expand(({ page, pageSize, total }) =>
          page * pageSize < total ? this.api.getEvents({ page: page + 1, pageSize }) : EMPTY,
        ),
        // The filter still works with cities from loaded events; the interceptor shows the error.
        catchError(() => EMPTY),
        takeUntilDestroyed(),
      )
      .subscribe((result) => this.remember(result.items));

    if (this.session.isAuthenticated()) {
      this.api
        .getSkills()
        .pipe(
          // The filter still works with skills from loaded events; the interceptor shows the error.
          catchError(() => of([])),
          takeUntilDestroyed(),
        )
        .subscribe((skills) => this.rememberSkills(skills));
    }
  }

  onPage(page: number): void {
    this.navigate({ ...this.query(), page }, false);
  }

  onRetry(): void {
    this.refresh$.next();
  }

  onClear(): void {
    const { sortBy, sortDir, pageSize } = this.query();
    this.navigate({ ...DEFAULT_EVENT_QUERY, sortBy, sortDir, pageSize }, false);
  }

  private applyForm(replaceUrl: boolean): void {
    // Control-level valueChanges fire before the group value updates, so read the controls.
    const value = this.form.controls;
    const [sortBy, sortDir] = value.sort.value.split(':');
    this.navigate(
      {
        search: value.search.value.trim(),
        city: value.city.value,
        skillId: value.skillId.value ? Number(value.skillId.value) : null,
        fromDate: value.fromDate.value,
        toDate: value.toDate.value,
        sortBy,
        sortDir: sortDir as SortDirection,
        page: 1,
        pageSize: Number(value.pageSize.value),
      },
      replaceUrl,
    );
  }

  private navigate(state: EventQueryState, replaceUrl: boolean): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toQueryParams(state),
      replaceUrl,
    });
  }

  /** The API compares StartDate <= toDate, so send the end of the day to include that whole day. */
  private toRequest(query: EventQueryState): EventQuery {
    const request = toBackendEventQuery(query);
    return query.toDate ? { ...request, toDate: `${query.toDate}T23:59:59` } : request;
  }

  private syncForm(query: EventQueryState): void {
    const { search } = this.form.controls;
    const sort = `${query.sortBy || 'startDate'}:${query.sortDir || (query.sortBy === 'newest' ? 'desc' : 'asc')}`;
    this.form.patchValue(
      {
        // Keep the raw text while it matches, so a space being typed is not removed.
        search: search.value.trim() === query.search ? search.value : query.search,
        city: query.city,
        skillId: query.skillId === null ? '' : String(query.skillId),
        fromDate: query.fromDate,
        toDate: query.toDate,
        sort: SORT_OPTIONS.some((option) => option.value === sort) ? sort : SORT_OPTIONS[0].value,
        pageSize: String(query.pageSize),
      },
      { emitEvent: false },
    );
  }

  private remember(events: readonly EventResponseDto[]): void {
    this.rememberSkills(events.flatMap((item) => item.requiredSkills));
    this.knownCities.update((known) => {
      const cities = new Map(known);
      for (const { city } of events) {
        const name = city.trim();
        if (name && !cities.has(name.toLowerCase())) cities.set(name.toLowerCase(), name);
      }
      return cities;
    });
  }

  private rememberSkills(skills: readonly EventSkillDto[]): void {
    if (!skills.length) return;
    this.knownSkills.update(
      (known) => new Map([...known, ...skills.map((skill) => [skill.id, skill.name] as const)]),
    );
  }
}
