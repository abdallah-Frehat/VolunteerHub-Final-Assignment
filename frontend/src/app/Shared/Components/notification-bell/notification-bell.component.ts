import { DatePipe } from '@angular/common';
import { Component, DestroyRef, ElementRef, HostListener, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { EMPTY, Observable, Subject, catchError, distinctUntilChanged, filter, finalize, map, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../../Core/load-state';
import { NotificationResponseDto, PageResult } from '../../../Models';
import { ApiClient } from '../../../Services/api-client';
import { ErrorService } from '../../../Services/error.service';
import { UnreadCountService } from '../../../Services/unread-count.service';
import { PagerComponent } from '../pager/pager.component';

type NotificationPage = PageResult<NotificationResponseDto>;

/** F60: the bell, its unread count, and the list it opens. Both always come from the API. */
@Component({
  selector: 'app-notification-bell',
  imports: [DatePipe, RouterLink, PagerComponent],
  templateUrl: './notification-bell.html',
  styleUrl: './notification-bell.css',
})
export class NotificationBellComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly element = inject(ElementRef<HTMLElement>);
  private readonly bell = viewChild.required<ElementRef<HTMLButtonElement>>('bell');
  readonly unread = inject(UnreadCountService);

  readonly open = signal(false);
  readonly reload$ = new Subject<{ quiet: boolean }>();
  readonly state = signal<LoadState<NotificationPage>>({ status: 'loading' });
  readonly busy = signal(false);
  readonly error = signal('');
  private page = 1;

  constructor() {
    inject(Router)
      .events.pipe(
        filter((event) => event instanceof NavigationEnd),
        map((event) => event.urlAfterRedirects.split('?')[0]),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.open.set(false);
        // Not when only a filter in the address changes.
        this.unread.refresh();
      });

    this.reload$
      .pipe(
        switchMap(({ quiet }) => {
          const request = this.api.getNotifications(this.page, 10);
          return quiet
            ? request.pipe(
                map((data): LoadState<NotificationPage> => ({ status: 'ready', data })),
                catchError(() => EMPTY),
              )
            : request.pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.state.set(state));
  }

  toggle(): void {
    if (this.open()) return this.close();
    this.open.set(true);
    this.error.set('');
    this.onPage(1);
    this.unread.refresh();
  }

  /** Focus goes back to the bell, unless the person already moved on by clicking elsewhere. */
  close(restoreFocus = true): void {
    if (!this.open()) return;
    this.open.set(false);
    if (restoreFocus) this.bell().nativeElement.focus();
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.close();
  }

  @HostListener('document:click', ['$event'])
  onOutsideClick(event: MouseEvent): void {
    // The path is fixed at the time of the click; the clicked button may be gone by now.
    if (!event.composedPath().includes(this.element.nativeElement)) this.close(false);
  }

  /** Only paths inside this application are followed. */
  internalLink(link: string | null): string | null {
    return link && /^\/(?!\/)/.test(link) ? link : null;
  }

  /** Not tied to this list: opening the linked event closes it while the request is running. */
  onOpen(item: NotificationResponseDto): void {
    this.close(false);
    if (item.isRead) return;
    this.api
      .markNotificationRead(item.id)
      .pipe(catchError(() => EMPTY))
      .subscribe(() => this.unread.refresh());
  }

  onRead(item: NotificationResponseDto): void {
    this.run(this.api.markNotificationRead(item.id));
  }

  onReadAll(): void {
    this.run(this.api.markAllNotificationsRead());
  }

  onPage(page: number): void {
    this.page = page;
    this.reload$.next({ quiet: false });
  }

  private run(request: Observable<unknown>): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    request
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => this.refresh(),
        error: (error: unknown) => {
          const info = this.errors.report(error);
          this.error.set(info.message);
          if (info.status !== 401) this.refresh();
        },
      });
  }

  private refresh(): void {
    this.reload$.next({ quiet: true });
    this.unread.refresh();
  }
}
