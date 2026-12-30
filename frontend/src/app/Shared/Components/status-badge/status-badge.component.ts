import { Component, input } from '@angular/core';
import { NgClass, NgStyle } from '@angular/common';
import { UiStatus } from '../../../Models/ui.models';
import { StatusLabelPipe } from '../../Pipes/status-label.pipe';

/** Status-driven styling with NgClass + NgStyle (F18). */
@Component({
  selector: 'app-status-badge',
  imports: [NgClass, NgStyle, StatusLabelPipe],
  templateUrl: './status-badge.html',
  styleUrl: './status-badge.css',
})
export class StatusBadgeComponent {
  readonly status = input.required<UiStatus>();

  readonly accent: Record<UiStatus, string> = {
    Draft: '#84651e',
    Published: '#304b65',
    Pending: '#84651e',
    Approved: '#304b65',
    Cancelled: '#a83f38',
  };
}
