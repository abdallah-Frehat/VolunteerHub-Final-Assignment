import { Component, DestroyRef, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Observable, finalize, map } from 'rxjs';
import { isEditableStatus } from '../../../Core/event-access';
import { ToastService } from '../../../Core/Services/toast.service';
import { EventResponseDto } from '../../../Models';
import { ApiClient } from '../../../Services/api-client';
import { ErrorService } from '../../../Services/error.service';
import { ConfirmDialogComponent } from '../confirm-dialog/confirm-dialog.component';

type EventAction = 'publish' | 'cancel' | 'delete';

const DIALOGS: Record<EventAction, { heading: string; message: string; confirm: string }> = {
  publish: {
    heading: 'Publish this event?',
    message:
      'Everyone will see it and volunteers can request its shifts. A published event cannot return to draft.',
    confirm: 'Publish event',
  },
  cancel: {
    heading: 'Cancel this event?',
    message:
      'Pending and approved sign-ups are cancelled and those volunteers are notified. This cannot be undone.',
    confirm: 'Cancel event',
  },
  delete: {
    heading: 'Delete this event?',
    message:
      'The event and its shifts are removed for good. An event with sign-ups can only be cancelled.',
    confirm: 'Delete event',
  },
};

/** F49: publish, cancel and delete one event, each after a confirmation. */
@Component({
  selector: 'app-event-actions',
  imports: [RouterLink, ConfirmDialogComponent],
  templateUrl: './event-actions.html',
})
export class EventActionsComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  readonly event = input.required<EventResponseDto>();
  /** The event as the API returned it. */
  readonly changed = output<EventResponseDto>();
  readonly deleted = output<void>();
  /** The API refused, so the shown event may be out of date. */
  readonly refused = output<void>();

  readonly editable = computed(() => isEditableStatus(this.event().status));
  readonly asking = signal<EventAction | null>(null);
  readonly dialog = computed(() => {
    const action = this.asking();
    return action ? DIALOGS[action] : null;
  });
  readonly busy = signal<EventAction | null>(null);
  readonly error = signal('');

  onConfirmed(): void {
    const action = this.asking();
    this.asking.set(null);
    if (!action || this.busy()) return;
    const { id, title } = this.event();
    this.busy.set(action);
    this.error.set('');
    this.request(action, id)
      .pipe(
        finalize(() => this.busy.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (event) => {
          if (event) {
            this.toast.success(
              `“${event.title}” is now ${event.status.toLowerCase()}.`,
              'Event updated',
            );
            this.changed.emit(event);
          } else {
            this.toast.success(`“${title}” was deleted.`, 'Event deleted');
            this.deleted.emit();
          }
        },
        error: (error: unknown) => {
          const info = this.errors.report(error);
          this.error.set(info.message);
          if (info.status !== 401) this.refused.emit();
        },
      });
  }

  private request(action: EventAction, id: number): Observable<EventResponseDto | null> {
    switch (action) {
      case 'publish':
        return this.api.publishEvent(id);
      case 'cancel':
        return this.api.cancelEvent(id);
      case 'delete':
        return this.api.deleteEvent(id).pipe(map(() => null));
    }
  }
}
