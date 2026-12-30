import { Component, computed, inject, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { SessionService } from '../../../Services/session.service';

export interface WorkspaceLink {
  label: string;
  url: string;
}

/** F31: role-scoped navigation derived only from the trusted session; no demo selector. */
@Component({
  selector: 'app-dashboard-sidebar',
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './dashboard-sidebar.html',
  styleUrl: './dashboard-sidebar.css',
})
export class DashboardSidebarComponent {
  readonly navigated = output<void>();
  readonly session = inject(SessionService);

  readonly links = computed<WorkspaceLink[]>(() => {
    const role = this.session.role();
    const items: WorkspaceLink[] = [{ label: 'Overview', url: '/dashboard' }];
    if (role === 'Volunteer') {
      items.push(
        { label: 'My shifts', url: '/dashboard/my-shifts' },
        { label: 'My hours', url: '/dashboard/history' },
        { label: 'QR check-in', url: '/dashboard/check-in' },
      );
    }
    if (role === 'Coordinator' || role === 'Admin') {
      items.push(
        { label: 'Manage events', url: '/dashboard/coordinator/events' },
        { label: 'Volunteer requests', url: '/dashboard/coordinator/signups' },
        { label: 'Volunteer directory', url: '/dashboard/coordinator/volunteers' },
        { label: 'Take QR code', url: '/dashboard/coordinator/qr-code' },
        { label: 'Attendance report', url: '/dashboard/coordinator/attendance' },
        { label: 'Hours report', url: '/dashboard/coordinator/reports' },
      );
    }
    if (role === 'Admin') {
      items.push(
        { label: 'Users and roles', url: '/dashboard/admin/users' },
        { label: 'Manage skills', url: '/dashboard/admin/skills' },
      );
    }
    items.push({ label: 'My profile', url: '/dashboard/profile' });
    return items;
  });
}
