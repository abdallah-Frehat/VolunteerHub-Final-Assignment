import { Injectable, inject } from '@angular/core';
import { Observable, forkJoin, map, of, switchMap } from 'rxjs';
import { EventResponseDto } from '../Models';
import { ApiClient } from './api-client';

/** The largest page GET /api/events returns. */
const PAGE_SIZE = 50;

/**
 * F51–F54: every event the signed-in staff member may manage, for the event menus.
 * The API reads the owner from the token.
 */
@Injectable({ providedIn: 'root' })
export class ManagedEventsService {
  private readonly api = inject(ApiClient);

  load(): Observable<EventResponseDto[]> {
    return this.page(1).pipe(
      switchMap((first) => {
        const pages = Math.ceil(first.total / PAGE_SIZE);
        const rest = Array.from({ length: Math.max(0, pages - 1) }, (_, index) =>
          this.page(index + 2),
        );
        return rest.length ? forkJoin(rest).pipe(map((others) => [first, ...others])) : of([first]);
      }),
      // An event can move between pages while they are read, so keep each id once.
      map((pages) => [
        ...new Map(pages.flatMap((page) => page.items).map((event) => [event.id, event])).values(),
      ]),
    );
  }

  private page(page: number) {
    return this.api.getEvents({
      mine: true,
      page,
      pageSize: PAGE_SIZE,
      sortBy: 'startDate',
      sortDir: 'desc',
    });
  }
}
