import { Component, input, output } from '@angular/core';
import { ConfirmDialogShellComponent } from '../confirm-dialog-shell/confirm-dialog-shell.component';

/** Shared confirmation dialog (F23) built on the projected dialog shell (F22). */
@Component({
  selector: 'app-confirm-dialog',
  imports: [ConfirmDialogShellComponent],
  templateUrl: './confirm-dialog.html',
  styleUrl: './confirm-dialog.css',
})
export class ConfirmDialogComponent {
  readonly heading = input('Please confirm');
  readonly message = input('');
  readonly confirmLabel = input('Confirm');
  readonly cancelLabel = input('Cancel');
  readonly confirmed = output<void>();
  readonly cancelled = output<void>();
}
