import { Routes } from '@angular/router';

/** F24 nested Admin section with the F57–F59 screens. */
export const adminRoutes: Routes = [
  {
    path: 'users',
    title: 'VolunteerHub · Users and roles',
    data: { breadcrumb: 'Users and roles' },
    loadComponent: () =>
      import('./admin-users/admin-users.component').then((m) => m.AdminUsersComponent),
  },
  {
    path: 'skills',
    title: 'VolunteerHub · Manage skills',
    data: { breadcrumb: 'Manage skills' },
    loadComponent: () =>
      import('./admin-skills/admin-skills.component').then((m) => m.AdminSkillsComponent),
  },
  // The API returns the global report to an Admin, so both roles share one screen.
  { path: 'reports', redirectTo: '/dashboard/coordinator/reports', pathMatch: 'full' },
];
