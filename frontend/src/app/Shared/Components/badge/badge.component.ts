import { Component, input } from '@angular/core';
import { NgClass } from '@angular/common';
import { StatusLabelPipe } from '../../Pipes/status-label.pipe';
import { UiStatus } from '../../../Models/ui.models';

/** Input-driven status badge (F23), using the template's `.status-*` classes. */
@Component({
  selector: 'app-badge',
  imports: [NgClass, StatusLabelPipe],
  templateUrl: './badge.html',
  styleUrl: './badge.css',
})
export class BadgeComponent {
  readonly status = input.required<UiStatus | string>();
}
