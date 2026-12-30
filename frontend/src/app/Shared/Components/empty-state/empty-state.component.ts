import { Component, booleanAttribute, input, output } from '@angular/core';

/** Empty / error state panel (F23, F37) with optional retry and clear-filters actions. */
@Component({
  selector: 'app-empty-state',
  templateUrl: './empty-state.html',
  styleUrl: './empty-state.css',
})
export class EmptyStateComponent {
  readonly heading = input('Nothing to show yet');
  readonly message = input('');
  readonly note = input('');
  readonly showRetry = input(true, { transform: booleanAttribute });
  readonly showClear = input(true, { transform: booleanAttribute });
  readonly retry = output<void>();
  readonly clearFilters = output<void>();
}
