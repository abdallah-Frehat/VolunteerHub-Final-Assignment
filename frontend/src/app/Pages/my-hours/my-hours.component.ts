import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { BehaviorSubject, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../Core/load-state';
import { VolunteerHoursHistoryResponseDto } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { BadgeComponent } from '../../Shared/Components/badge/badge.component';
import { EmptyStateComponent } from '../../Shared/Components/empty-state/empty-state.component';
import { SkeletonListComponent } from '../../Shared/Components/skeleton-list/skeleton-list.component';

/** F43: credited hours and attended shifts from GET /api/volunteers/me/history. */
@Component({
  selector: 'app-my-hours',
  imports: [DatePipe, DecimalPipe, RouterLink, BadgeComponent, EmptyStateComponent, SkeletonListComponent],
  templateUrl: './my-hours.html',
})
export class MyHoursComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly refresh$ = new BehaviorSubject<void>(undefined);

  readonly state = toSignal(
    this.refresh$.pipe(
      switchMap(() => this.api.getMyHoursHistory().pipe(toLoadState(this.errors))),
    ),
    { initialValue: { status: 'loading' } as LoadState<VolunteerHoursHistoryResponseDto> },
  );

  onRetry(): void {
    this.refresh$.next();
  }
}
