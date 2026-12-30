import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Data } from '@angular/router';

/**
 * F24 route-map destination for planned screens whose feature missions come later.
 * Navigation structure only: no API calls, auth logic, or local demo records.
 */
@Component({
  selector: 'app-route-placeholder',
  templateUrl: './route-placeholder.html',
  styleUrl: './route-placeholder.css',
})
export class RoutePlaceholderComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly data = toSignal(this.route.data, { initialValue: {} as Data });

  readonly label = computed(() => String(this.data()['breadcrumb'] ?? 'Planned screen'));
  readonly mission = computed(() => String(this.data()['mission'] ?? 'a later mission'));
}
