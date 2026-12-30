import { Routes } from '@angular/router';
import { roleGuard } from '../Guards/role.guard';

/** Workspace pages outside the staff and Admin sections. */
export const workspaceRoutes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'VolunteerHub · Overview',
    data: { breadcrumb: 'Overview' },
    loadComponent: () =>
      import('./dashboard/dashboard.component').then((m) => m.DashboardComponent),
  },
  {
    // The Stage 2 component examples; not linked from the navigation, removed with F63.
    path: 'ui-kit',
    title: 'VolunteerHub · UI kit examples',
    data: { breadcrumb: 'UI kit examples' },
    loadComponent: () => import('./overview/overview.component').then((m) => m.OverviewComponent),
  },
  {
    path: 'my-shifts',
    canActivate: [roleGuard('Volunteer')],
    title: 'VolunteerHub · My shifts',
    data: { breadcrumb: 'My shifts' },
    loadComponent: () => import('./my-shifts/my-shifts.component').then((m) => m.MyShiftsComponent),
  },
  {
    path: 'history',
    canActivate: [roleGuard('Volunteer')],
    title: 'VolunteerHub · My hours',
    data: { breadcrumb: 'My hours' },
    loadComponent: () => import('./my-hours/my-hours.component').then((m) => m.MyHoursComponent),
  },
  {
    path: 'check-in',
    canActivate: [roleGuard('Volunteer')],
    title: 'VolunteerHub · QR check-in',
    data: { breadcrumb: 'QR check-in' },
    loadComponent: () => import('./check-in/check-in.component').then((m) => m.CheckInComponent),
  },
  {
    path: 'profile',
    title: 'VolunteerHub · My profile',
    data: { breadcrumb: 'My profile' },
    loadComponent: () => import('./profile/profile.component').then((m) => m.ProfileComponent),
  },
  // F60: notifications open as a list from the bell; an old link lands on the overview.
  { path: 'notifications', pathMatch: 'full', redirectTo: '' },
];
