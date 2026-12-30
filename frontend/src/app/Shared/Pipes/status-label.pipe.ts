import { Pipe, PipeTransform } from '@angular/core';
import { UiStatus } from '../../Models/ui.models';

/** Pure display-only pipe for Stage 2 status and duration labels (F19). */
@Pipe({ name: 'statusLabel', pure: true })
export class StatusLabelPipe implements PipeTransform {
  transform(value: UiStatus | string | number, kind: 'status' | 'duration' = 'status'): string {
    if (kind === 'duration') {
      const hours = Number(value);
      return Number.isFinite(hours) && hours >= 0 ? `${hours} h` : '—';
    }
    switch (value) {
      case 'Draft': return 'Draft · not published';
      case 'Published': return 'Published';
      case 'Pending': return 'Awaiting review';
      case 'Approved': return 'Approved';
      case 'Cancelled': return 'Cancelled';
      case 'NoShow': return 'No show';
      default: return value === '' || value === null || value === undefined ? 'Unknown' : String(value);
    }
  }
}
