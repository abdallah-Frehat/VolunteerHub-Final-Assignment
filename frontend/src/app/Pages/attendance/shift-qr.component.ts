import {
  Component,
  DestroyRef,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, exhaustMap, map, of, switchMap, takeWhile, timer } from 'rxjs';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';

/**
 * The API replaces a code 30 seconds after creating it, and only when the code is requested again.
 * Its age is not in the response, so asking every 5 seconds keeps an expired code off the screen.
 */
export const QR_REFRESH_MS = 5000;

/** F53: shows the QR image of one shift, exactly as the API returned it. */
@Component({
  selector: 'app-shift-qr',
  templateUrl: './shift-qr.html',
  styleUrl: './shift-qr.css',
})
export class ShiftQrComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);

  readonly shiftId = input.required<number>();
  /** Emitted with each new image, so the page can refresh its counts. */
  readonly refreshed = output<void>();

  readonly visible = signal(false);
  readonly image = signal('');
  readonly error = signal('');
  private readonly run$ = new Subject<number | null>();

  constructor() {
    this.run$
      .pipe(
        switchMap((shiftId) =>
          shiftId === null
            ? of(null)
            : timer(0, QR_REFRESH_MS).pipe(
                exhaustMap(() =>
                  this.api.getShiftQr(shiftId).pipe(
                    map((blob) => ({ blob, error: '' })),
                    catchError((error: unknown) =>
                      of({ blob: null, error: this.errors.report(error).message }),
                    ),
                  ),
                ),
                // Stop after a failure: an old code would only be refused when it is scanned.
                takeWhile((result) => result.blob !== null, true),
              ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        this.setImage(result?.blob ?? null);
        this.error.set(result?.error ?? '');
        if (result?.blob) this.refreshed.emit();
      });

    // Another shift needs its own request; never leave the previous shift's code on the screen.
    effect(() => {
      this.shiftId();
      untracked(() => this.hide());
    });
    inject(DestroyRef).onDestroy(() => this.setImage(null));
  }

  show(): void {
    this.visible.set(true);
    this.error.set('');
    this.run$.next(this.shiftId());
  }

  hide(): void {
    this.visible.set(false);
    this.run$.next(null);
  }

  private setImage(blob: Blob | null): void {
    if (this.image()) URL.revokeObjectURL(this.image());
    this.image.set(blob ? URL.createObjectURL(blob) : '');
  }
}
