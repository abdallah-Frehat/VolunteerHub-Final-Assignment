import { Component, input, output } from '@angular/core';
import { ShowcaseSignup } from '../../../Models/ui.models';
import { StatusBadgeComponent } from '../status-badge/status-badge.component';

/** Presentational table with an input list and row action output (F21). */
@Component({
  selector: 'app-signup-table',
  imports: [StatusBadgeComponent],
  templateUrl: './signup-table.html',
  styleUrl: './signup-table.css',
})
export class SignupTableComponent {
  readonly signups = input.required<ShowcaseSignup[]>();
  readonly inspect = output<number>();
}
