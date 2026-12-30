import { Component, computed, input, linkedSignal } from '@angular/core';

const FALLBACK_IMAGE = '/images/community.svg';

/** F37: event cover that falls back to a bundled image and never shows a broken-image icon. */
@Component({
  selector: 'app-cover-image',
  templateUrl: './cover-image.html',
  styleUrl: './cover-image.css',
})
export class CoverImageComponent {
  readonly src = input<string | null>(null);
  readonly alt = input('');

  /** Failed loads for the current src: 1 = use the bundled image, 2 = plain background only. */
  private readonly failures = linkedSignal({ source: this.src, computation: () => 0 });
  readonly current = computed(() => {
    const own = this.src()?.trim();
    const sources = own ? [own, FALLBACK_IMAGE] : [FALLBACK_IMAGE];
    return sources[this.failures()] ?? null;
  });

  onError(): void {
    this.failures.update((count) => count + 1);
  }
}
