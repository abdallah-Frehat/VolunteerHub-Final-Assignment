import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, ElementRef, afterNextRender, inject, Injector, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { parseCheckInLink } from '../../Core/check-in-link';
import { CameraProblem, cameraProblem, openCamera, watchForQr } from '../../Core/qr-camera';
import { ShiftCheckInResponse } from '../../Models';
import { ApiClient } from '../../Services/api-client';
import { ErrorService } from '../../Services/error.service';
import { SessionService } from '../../Services/session.service';

type View =
  | { step: 'ready' | 'opening' | 'scanning' | 'sending' }
  | { step: 'done'; result: ShiftCheckInResponse }
  | { step: 'already' }
  | { step: 'failed'; reason: string };

const CAMERA_PROBLEMS: Record<CameraProblem, string> = {
  denied: 'This site is not allowed to use your camera. You can allow it in your browser settings.',
  missing: 'No camera was found on this device.',
  busy: 'Another app is using your camera. Close it and scan again.',
  unsupported: 'This browser cannot open the camera here.',
};

/**
 * F44: scanning the coordinator's QR code records attendance at once, through
 * POST /api/shiftqr/{id}/check-in. Nothing is typed. When it does not work, the volunteer is sent
 * to the coordinator, who records it from the Attendance page.
 */
@Component({
  selector: 'app-check-in',
  imports: [DatePipe, DecimalPipe, RouterLink],
  templateUrl: './check-in.html',
  styleUrl: './check-in.css',
})
export class CheckInComponent {
  private readonly api = inject(ApiClient);
  private readonly errors = inject(ErrorService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly video = viewChild<ElementRef<HTMLVideoElement>>('video');
  readonly session = inject(SessionService);

  readonly view = signal<View>({ step: 'ready' });
  /** Shown over the camera while it keeps looking. */
  readonly hint = signal('');

  private stream: MediaStream | null = null;
  private stopWatching: () => void = () => undefined;
  /** Counts scans, so a camera that opens after the volunteer left or stopped is closed again. */
  private attempt = 0;

  constructor() {
    this.destroyRef.onDestroy(() => this.stopCamera());
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const shift = params.get('shift') ?? '';
      const token = (params.get('token') ?? '').trim();
      const scan = params.has('scan');
      if (!shift && !token && !scan) return;
      // Keep the short-lived token out of the address bar and browser history.
      void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
      if (scan) void this.scan();
      // The code was scanned with the phone's own camera app, which opened its link here.
      else if (/^[1-9]\d{0,9}$/.test(shift) && token) this.send(Number(shift), token);
      else this.fail('This check-in link is not complete.');
    });
  }

  async scan(): Promise<void> {
    this.stopCamera();
    const attempt = this.attempt;
    this.hint.set('');
    this.view.set({ step: 'opening' });
    try {
      const stream = await openCamera();
      if (attempt !== this.attempt) {
        stream.getTracks().forEach((track) => track.stop());
        return;
      }
      this.stream = stream;
      this.view.set({ step: 'scanning' });
      afterNextRender({ read: () => this.watch(stream) }, { injector: this.injector });
    } catch (error: unknown) {
      if (attempt === this.attempt) this.fail(CAMERA_PROBLEMS[cameraProblem(error)]);
    }
  }

  stop(): void {
    this.stopCamera();
    this.view.set({ step: 'ready' });
  }

  private watch(stream: MediaStream): void {
    const video = this.video()?.nativeElement;
    if (!video) return;
    video.srcObject = stream;
    // A refused play() leaves the first frame; the watcher then keeps waiting for pixels.
    void video.play().catch(() => undefined);
    this.stopWatching = watchForQr(video, (text) => {
      const link = parseCheckInLink(text);
      if (!link) {
        this.hint.set('That is not a VolunteerHub check-in code. Scan the one on the coordinator’s screen.');
        return false;
      }
      navigator.vibrate?.(80);
      this.send(link.shiftId, link.token);
      return true;
    });
  }

  private send(shiftId: number, token: string): void {
    this.stopCamera();
    this.view.set({ step: 'sending' });
    this.api
      .checkIn(shiftId, { token })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => this.view.set({ step: 'done', result }),
        error: (error: unknown) => {
          const info = this.errors.report(error);
          if (info.status === 409 && /already/i.test(info.message)) this.view.set({ step: 'already' });
          else this.fail(info.status ? info.message : 'There is no connection right now.');
        },
      });
  }

  private fail(reason: string): void {
    this.stopCamera();
    this.view.set({ step: 'failed', reason });
  }

  private stopCamera(): void {
    this.attempt++;
    this.stopWatching();
    this.stream?.getTracks().forEach((track) => track.stop());
    this.stream = null;
  }
}
