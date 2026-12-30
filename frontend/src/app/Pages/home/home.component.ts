import { formatDate } from '@angular/common';
import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { BehaviorSubject, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { EventResponseDto, PageResult } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { EventCardComponent } from '../../Shared/Components/event-card/event-card.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/** Public home page (F12) with the next three events from GET /api/events (F37). */
@Component({
  selector: 'app-home',
  imports: [RouterLink, EmptyStateComponent, EventCardComponent, SkeletonListComponent],
  templateUrl: './home.html',
  styleUrl: './home.css',
})
export class HomeComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly refresh$ = new BehaviorSubject<void>(undefined);

  readonly session = inject(SessionService);
  readonly state = toSignal(
    this.refresh$.pipe(
      switchMap(() =>
        this.api
          .getEvents({
            page: 1,
            pageSize: 3,
            fromDate: formatDate(new Date(), 'yyyy-MM-dd', 'en-US'),
            sortBy: 'startDate',
            sortDir: 'asc',
          })
          .pipe(toLoadState(this.errors)),
      ),
    ),
    { initialValue: { status: 'loading' } as LoadState<PageResult<EventResponseDto>> },
  );

  onRetry(): void {
    this.refresh$.next();
  }
}
