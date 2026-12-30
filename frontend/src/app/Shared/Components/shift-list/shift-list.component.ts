import { DatePipe } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { ShowcaseShift } from '../../../Models/ui.models';
import { StatusLabelPipe } from '../../Pipes/status-label.pipe';

/** Presentational shift list with @switch status branches (F17, F19, F21). */
@Component({
  selector: 'app-shift-list',
  imports: [DatePipe, StatusLabelPipe],
  templateUrl: './shift-list.html',
  styleUrl: './shift-list.css',
})
export class ShiftListComponent {
  readonly shifts = input.required<ShowcaseShift[]>();
  readonly selectShift = output<number>();
}
