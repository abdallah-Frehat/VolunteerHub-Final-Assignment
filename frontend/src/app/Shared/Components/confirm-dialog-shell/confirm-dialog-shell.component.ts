import {
  Component,
  DOCUMENT,
  DestroyRef,
  ElementRef,
  HostListener,
  afterNextRender,
  inject,
  input,
  output,
  viewChild,
} from '@angular/core';

/** Projected dialog frame (F22). Keyboard focus stays inside it and then returns to the opener. */
@Component({
  selector: 'app-confirm-dialog-shell',
  templateUrl: './confirm-dialog-shell.html',
  styleUrl: './confirm-dialog-shell.css',
})
export class ConfirmDialogShellComponent {
  private readonly document = inject(DOCUMENT);
  private readonly dialog = viewChild.required<ElementRef<HTMLElement>>('dialog');

  /** The accessible name of the dialog. */
  readonly label = input('');
  readonly closeRequested = output<void>();

  constructor() {
    const opener = this.document.activeElement as HTMLElement | null;
    afterNextRender(() => (this.controls()[0] ?? this.dialog().nativeElement).focus());
    inject(DestroyRef).onDestroy(() => opener?.focus?.());
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.closeRequested.emit();
  }

  @HostListener('keydown.tab', ['$event', 'false'])
  @HostListener('keydown.shift.tab', ['$event', 'true'])
  onTab(event: Event, backwards: boolean): void {
    const controls = this.controls();
    const index = controls.indexOf(this.document.activeElement as HTMLElement);
    const atEdge = backwards ? index <= 0 : index === controls.length - 1;
    if (!atEdge || !controls.length) return;
    event.preventDefault();
    controls[backwards ? controls.length - 1 : 0].focus();
  }

  private controls(): HTMLElement[] {
    return Array.from(
      this.dialog().nativeElement.querySelectorAll<HTMLElement>(
        'button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), a[href]',
      ),
    );
  }
}
