import { DatePipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { EMPTY, Observable, Subject, catchError, finalize, map, merge, switchMap } from 'rxjs';
import { LoadState, toLoadState } from '../../../Core/load-state';
import { positiveIntParam, stringParam } from '../../../Core/query-params';
import { ToastService } from '../../../Core/Services/toast.service';
import { AdminUserListItemDto, PagedResultDto, ROLES, Role, isRole } from '../../../Models';
import { ApiClient } from '../../../Services/api-client';
import { ErrorService } from '../../../Services/error.service';
import { SessionService } from '../../../Services/session.service';
import { ConfirmDialogComponent } from '../../../Shared/Components/confirm-dialog/confirm-dialog.component';
import { EmptyStateComponent } from '../../../Shared/Components/empty-state/empty-state.component';
import { PagerComponent } from '../../../Shared/Components/pager/pager.component';
import { SkeletonListComponent } from '../../../Shared/Components/skeleton-list/skeleton-list.component';

type UserPage = PagedResultDto<AdminUserListItemDto>;

/** A role or status change waiting for confirmation. */
interface PendingChange {
  user: AdminUserListItemDto;
  heading: string;
  message: string;
  confirmLabel: string;
  done: string;
  request: Observable<unknown>;
}

/** F57: search users, change their role and activate or deactivate their account. */
@Component({
  selector: 'app-admin-users',
  imports: [
    DatePipe,
    ConfirmDialogComponent,
    EmptyStateComponent,
    PagerComponent,
    SkeletonListComponent,
  ],
  templateUrl: './admin-users.html',
})
export class AdminUsersComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly session = inject(SessionService);
  readonly roles = ROLES;

  readonly search = signal('');
  readonly role = signal<Role | ''>('');
  readonly isActive = signal<'true' | 'false' | ''>('');
  private readonly page = signal(1);
  readonly filtered = computed(
    () => this.search() !== '' || this.role() !== '' || this.isActive() !== '',
  );

  readonly reload$ = new Subject<{ quiet: boolean }>();
  readonly state = signal<LoadState<UserPage>>({ status: 'loading' });
  readonly pending = signal<PendingChange | null>(null);
  readonly busyId = signal<number | null>(null);
  readonly rowError = signal<{ userId: number; message: string } | null>(null);

  constructor() {
    merge(
      this.route.queryParamMap.pipe(
        map((params) => {
          const role = stringParam(params, 'role');
          const isActive = stringParam(params, 'isActive');
          this.search.set(stringParam(params, 'search'));
          this.role.set(isRole(role) ? role : '');
          this.isActive.set(isActive === 'true' || isActive === 'false' ? isActive : '');
          this.page.set(positiveIntParam(params, 'page', 1));
          this.rowError.set(null);
          return { quiet: false };
        }),
      ),
      this.reload$,
    )
      .pipe(
        switchMap(({ quiet }) => {
          const request = this.api.getAdminUsers({
            search: this.search(),
            role: this.role(),
            isActive: this.isActive(),
            page: this.page(),
            pageSize: 10,
          });
          return quiet
            ? request.pipe(
                map((data): LoadState<UserPage> => ({ status: 'ready', data })),
                catchError(() => EMPTY),
              )
            : request.pipe(toLoadState(this.errors));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((state) => this.state.set(state));
  }

  onFilter(name: 'search' | 'role' | 'isActive', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLSelectElement).value.trim();
    this.setQuery({ [name]: value || null, page: null });
  }

  onPage(page: number): void {
    this.setQuery({ page: page > 1 ? page : null });
  }

  onClear(): void {
    this.setQuery({ search: null, role: null, isActive: null, page: null });
  }

  onRole(user: AdminUserListItemDto, event: Event): void {
    const select = event.target as HTMLSelectElement;
    const roleName = select.value;
    // The row keeps showing the saved role until the API confirms the new one.
    select.value = user.roleName;
    if (!isRole(roleName) || roleName === user.roleName) return;
    this.pending.set({
      user,
      heading: 'Change this role?',
      message: `${user.fullName} becomes ${roleName}. It applies the next time they sign in.`,
      confirmLabel: 'Change role',
      done: `${user.fullName} is now ${roleName}.`,
      request: this.api.assignUserRole(user.id, { roleName }),
    });
  }

  onActive(user: AdminUserListItemDto): void {
    const isActive = !user.isActive;
    this.pending.set({
      user,
      heading: isActive ? 'Activate this account?' : 'Deactivate this account?',
      message: isActive
        ? `${user.fullName} can sign in again.`
        : `${user.fullName} can no longer sign in. A session that is already open ends when it expires.`,
      confirmLabel: isActive ? 'Activate' : 'Deactivate',
      done: `${user.fullName} is now ${isActive ? 'active' : 'inactive'}.`,
      request: this.api.setUserActiveStatus(user.id, { isActive }),
    });
  }

  onConfirmed(): void {
    const change = this.pending();
    this.pending.set(null);
    if (!change || this.busyId() !== null) return;
    const userId = change.user.id;
    this.busyId.set(userId);
    this.rowError.set(null);
    change.request
      .pipe(
        finalize(() => this.busyId.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.toast.success(change.done, 'User updated');
          this.reload$.next({ quiet: true });
        },
        error: (error: unknown) =>
          this.rowError.set({ userId, message: this.errors.report(error).message }),
      });
  }

  private setQuery(queryParams: Record<string, string | number | null>): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams,
      queryParamsHandling: 'merge',
    });
  }
}
