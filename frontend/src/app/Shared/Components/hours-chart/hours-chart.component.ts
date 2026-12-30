import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { MonthlyHoursPointDto } from '../../../Models';

/** Credited hours as one column per month (F46, and the Volunteer overview). */
@Component({
  selector: 'app-hours-chart',
  imports: [DatePipe, DecimalPipe],
  templateUrl: './hours-chart.html',
  styleUrl: './hours-chart.css',
})
export class HoursChartComponent {
  readonly points = input.required<MonthlyHoursPointDto[]>();

  readonly months = computed(() => {
    const highest = Math.max(...this.points().map((point) => point.hours), 0);
    return this.points().map((point) => ({
      ...point,
      // "2026-07" is read as local midnight, so the label never moves to another month.
      date: `${point.month}-01T00:00:00`,
      percent: highest > 0 ? (point.hours / highest) * 100 : 0,
    }));
  });
  readonly noHours = computed(() => this.months().every((point) => point.hours === 0));
}
