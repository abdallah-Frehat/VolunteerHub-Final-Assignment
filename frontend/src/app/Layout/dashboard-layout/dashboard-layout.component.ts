import { Component, DestroyRef, HostListener, computed, inject, signal } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { DashboardHeaderComponent } from './dashboard-header/dashboard-header.component';
import { DashboardSidebarComponent } from './dashboard-sidebar/dashboard-sidebar.component';
import { DashboardFooterComponent } from './dashboard-footer/dashboard-footer.component';
import { UnreadCountService } from '../../Services/unread-count.service';
import { BreadcrumbsComponent } from '../../Shared/Components/breadcrumbs/breadcrumbs.component';

/** Workspace shell (F11, F13, F24, F28, F31); no demo role authority. */
@Component({
  selector: 'app-dashboard-layout',
  imports: [
    RouterOutlet,
    DashboardHeaderComponent,
    DashboardSidebarComponent,
    DashboardFooterComponent,
    BreadcrumbsComponent,
  ],
  providers: [UnreadCountService],
  templateUrl: './dashboard-layout.html',
  styleUrl: './dashboard-layout.css',
})
export class DashboardLayoutComponent {
  /** From 992px the sidebar stands beside the page and starts open; below, it opens over the page. */
  private readonly query =
    typeof window !== 'undefined' && window.matchMedia ? window.matchMedia('(min-width: 992px)') : null;
  readonly wide = signal(this.query?.matches ?? true);
  private readonly openBeside = signal(true);
  private readonly openOver = signal(false);
  readonly sidebarOpen = computed(() => (this.wide() ? this.openBeside() : this.openOver()));

  constructor() {
    const onChange = (event: MediaQueryListEvent) => {
      this.wide.set(event.matches);
      this.openOver.set(false);
    };
    this.query?.addEventListener('change', onChange);
    inject(DestroyRef).onDestroy(() => this.query?.removeEventListener('change', onChange));
  }

  onToggle(): void {
    (this.wide() ? this.openBeside : this.openOver).update((open) => !open);
  }

  /** Following a link, Escape and the backdrop close only the sidebar that covers the page. */
  @HostListener('document:keydown.escape')
  onCloseOver(): void {
    this.openOver.set(false);
  }
}
