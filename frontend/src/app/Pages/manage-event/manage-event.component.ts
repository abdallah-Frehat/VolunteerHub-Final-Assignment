import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, combineLatest, of, startWith, switchMap } from 'rxjs';
import { canManageEvent, isEditableStatus } from '../../Core/event-access';
import { LoadState, toLoadState } from '../../Core/load-state';
import { readRouteId } from '../../Core/query-params';
import { EventResponseDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { CoverImageComponent } from '../../Shared/Components/cover-image/cover-image.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { EventActionsComponent } from '../../Shared/Components/event-actions/event-actions.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/** F49 / F50: one managed event with its shifts, approved places and next steps. */
@Component({
  selector: 'app-manage-event',
  imports: [
    DatePipe,
    RouterLink,
    BadgeComponent,
    CoverImageComponent,
    EmptyStateComponent,
    EventActionsComponent,
    SkeletonListComponent,
  ],
  templateUrl: './manage-event.html',
  styleUrl: './manage-event.css',
})
export class ManageEventComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);

  readonly reload$ = new Subject<void>();
  /** null when the URL holds no usable event id. */
  readonly state = signal<LoadState<EventResponseDto> | null>({ status: 'loading' });
  readonly event = computed(() => {
    const state = this.state();
    return state?.status === 'ready' ? state.data : null;
  });
  readonly canManage = computed(() => {
    const event = this.event();
    return event !== null && canManageEvent(event, this.session.role(), this.session.userId());
  });
  readonly editable = computed(() => {
    const event = this.event();
    return event !== null && isEditableStatus(event.status);
  });

  constructor() {
    combineLatest([inject(ActivatedRoute).paramMap, this.reload$.pipe(startWith(undefined))])
      .pipe(
        switchMap(([params]) => {
          const id = readRouteId(params);
          return id === null ? of(null) : this.api.getEvent(id).pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.state.set(state));
  }

  onChanged(event: EventResponseDto): void {
    this.state.set({ status: 'ready', data: event });
  }

  onDeleted(): void {
    void this.router.navigateByUrl('/dashboard/coordinator/events');
  }
}
