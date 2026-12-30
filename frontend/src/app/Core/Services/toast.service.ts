import { isPlatformBrowser } from '@angular/common';
import { DestroyRef, PLATFORM_ID, Service, inject, signal } from '@angular/core';
import { Toast, ToastType } from '../../Models/ui.models';

/** Application-wide toast state, following the Dalil Academy LMS with Toast pattern. */
@Service()
export class ToastService {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly destroyRef = inject(DestroyRef);
  private readonly timers = new Set<ReturnType<typeof setTimeout>>();
  private readonly state = signal<Toast[]>([]);
  private nextId = 1;

  readonly items = this.state.asReadonly();

  constructor() {
    this.destroyRef.onDestroy(() => {
      for (const timer of this.timers) clearTimeout(timer);
      this.timers.clear();
    });
  }

  show(type: ToastType, message: string, title = '', duration = 4000): void {
    // Toasts are browser UI only; never create timers during server rendering.
    if (!isPlatformBrowser(this.platformId)) return;

    // Requests that fail together for the same reason need one message, not one each.
    const shown = this.state().some(
      (item) => item.type === type && item.title === title && item.message === message,
    );
    if (shown) return;

    const toast: Toast = { id: this.nextId++, type, title, message };
    this.state.update((items) => [...items, toast]);

    if (duration > 0) {
      const timer = setTimeout(() => {
        this.timers.delete(timer);
        this.remove(toast.id);
      }, duration);
      this.timers.add(timer);
    }
  }

  success(message: string, title = 'Success'): void {
    this.show('success', message, title);
  }

  error(message: string, title = 'Notice'): void {
    this.show('error', message, title, 6000);
  }

  info(message: string, title = 'Info'): void {
    this.show('info', message, title);
  }

  warning(message: string, title = 'Warning'): void {
    this.show('warning', message, title, 5000);
  }

  remove(id: number): void {
    this.state.update((items) => items.filter((item) => item.id !== id));
  }

  clear(): void {
    this.state.set([]);
  }
}
