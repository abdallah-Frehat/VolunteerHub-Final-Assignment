import { Component, HostListener, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { ApiClient } from '../../../Services/api-client';
import { SessionService } from '../../../Services/session.service';

/** Public navigation with an accessible mobile menu toggle (F11, F13). */
@Component({
  selector: 'app-public-header',
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './public-header.html',
  styleUrl: './public-header.css',
})
export class PublicHeaderComponent {
  private readonly router = inject(Router);
  private readonly api = inject(ApiClient);
  readonly open = signal(false);
  readonly session = inject(SessionService);

  close(): void {
    this.open.set(false);
  }

  /** F28: as in the workspace, ends the session and leaves a page that may show the user's own data. */
  onLogout(): void {
    this.close();
    this.api.logout().subscribe({ next: () => undefined, error: () => undefined });
    this.session.clear();
    void this.router.navigateByUrl('/auth/login');
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.close();
  }
}
