import { Component, booleanAttribute, input, output } from '@angular/core';
import { NgClass } from '@angular/common';

/** Shared action button (F23), styled with the approved template palette. */
@Component({
  selector: 'app-button',
  imports: [NgClass],
  templateUrl: './button.html',
  styleUrl: './button.css',
})
export class ButtonComponent {
  readonly label = input.required<string>();
  readonly variant = input<'primary' | 'outline' | 'link'>('primary');
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly pressed = input<boolean | undefined>(undefined);
  readonly activated = output<void>();
}
