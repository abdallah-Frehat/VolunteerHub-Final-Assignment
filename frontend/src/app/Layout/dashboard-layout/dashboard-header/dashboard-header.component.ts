import { Component, ElementRef, HostListener, inject, input, output, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ApiClient } from '../../../Services/api-client';
import { SessionService } from '../../../Services/session.service';
import { NotificationBellComponent } from '../../../Shared/Components/notification-bell/notification-bell.component';

/** Workspace topbar (F11, F13, F28, F31): displays the trusted session and logout. */
@Component({
  selector: 'app-dashboard-header',
  imports: [RouterLink, NotificationBellComponent],
  templateUrl: './dashboard-header.html',
  styleUrl: './dashboard-header.css',
})
export class DashboardHeaderComponent {
  readonly toggle = output<void>();
  readonly account = signal(false);
  readonly sidebarOpen = input(true);
  private readonly element = inject(ElementRef<HTMLElement>);
  private readonly router = inject(Router);
  private readonly api = inject(ApiClient);

  readonly session = inject(SessionService);

  /** F28: clears the local session and the browser-only Hangfire cookie endpoint. */
  onLogout(): void {
    this.account.set(false);
    this.api.logout().subscribe({ next: () => undefined, error: () => undefined });
    this.session.clear();
    void this.router.navigateByUrl('/auth/login');
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.account.set(false);
  }

  @HostListener('document:click', ['$event'])
  onOutsideClick(event: MouseEvent): void {
    if (!this.element.nativeElement.contains(event.target as Node)) this.account.set(false);
  }
}
