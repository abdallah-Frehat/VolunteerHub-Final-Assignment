import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter, scan, startWith } from 'rxjs';

export interface BreadcrumbItem {
  label: string;
  url: string;
  link: boolean;
}

/** F24: breadcrumb trail derived from the active route hierarchy and route data. */
@Component({
  selector: 'app-breadcrumbs',
  imports: [RouterLink],
  templateUrl: './breadcrumbs.html',
  styleUrl: './breadcrumbs.css',
})
export class BreadcrumbsComponent {
  private readonly router = inject(Router);

  // Rebuilds the trail on every successful navigation, including direct URL loads.
  private readonly navigationCount = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      scan((count) => count + 1, 0),
      startWith(0),
    ),
  );

  readonly items = computed<BreadcrumbItem[]>(() => {
    this.navigationCount();
    const trail: BreadcrumbItem[] = [];
    let current: ActivatedRoute | null | undefined = this.router.routerState.root;
    let url = '';

    while (current) {
      const snapshot = current.snapshot;
      const segments = snapshot.url.map((segment) => segment.path);
      if (segments.length) url += `/${segments.join('/')}`;

      const label = snapshot.data['breadcrumb'];
      if (typeof label === 'string' && label) {
        // Parent sections with no index route must not render a link to a 404 wildcard.
        const link = snapshot.data['breadcrumbLink'] !== false;
        trail.push({ label, url: url || '/', link });
      }
      current = current.firstChild;
    }
    return trail;
  });

  trackBreadcrumb(index: number, item: BreadcrumbItem): string {
    return `${index}:${item.url}:${item.label}`;
  }
}
