import { Component, input, output } from '@angular/core';

export type TableRow = Record<string, string | number>;

/** Presentational table with column inputs and row action outputs (F23). */
@Component({
  selector: 'app-data-table',
  templateUrl: './data-table.html',
  styleUrl: './data-table.css',
})
export class DataTableComponent {
  readonly columns = input.required<string[]>();
  readonly rows = input.required<TableRow[]>();
  readonly rowAction = output<TableRow>();
}
