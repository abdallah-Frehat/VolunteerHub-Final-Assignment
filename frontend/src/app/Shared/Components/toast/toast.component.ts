import { Component, booleanAttribute, input, output } from '@angular/core';
import { NgClass } from '@angular/common';
import { ToastType } from '../../../Models/ui.models';

/** Presentational toast (F23) — receives data via input(), emits dismiss via output(). */
@Component({
  selector: 'app-toast',
  imports: [NgClass],
  templateUrl: './toast.html',
  styleUrl: './toast.css',
})
export class ToastComponent {
  readonly message = input.required<string>();
  readonly title = input('');
  readonly type = input<ToastType>('info');
  readonly dismissible = input(true, { transform: booleanAttribute });
  readonly dismissed = output<void>();
}
