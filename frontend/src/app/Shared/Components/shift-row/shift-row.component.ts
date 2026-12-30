import { DatePipe } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { ShowcaseShift } from '../../../Models/ui.models';
import { StatusLabelPipe } from '../../Pipes/status-label.pipe';

/** Presentational shift row with input()/output() only (F21). */
@Component({
  selector: 'app-shift-row',
  imports: [DatePipe, StatusLabelPipe],
  templateUrl: './shift-row.html',
  styleUrl: './shift-row.css',
})
export class ShiftRowComponent {
  readonly shift = input.required<ShowcaseShift>();
  readonly requested = output<number>();
}
