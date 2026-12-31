import { Routes } from '@angular/router';
import { authGuard } from './Guards/auth.guard';
import { roleGuard } from './Guards/role.guard';

/**
 * F24 route tree extended in F25–F34 with typed URL state, real auth routes,
 * role guards from the trusted session, reactive forms and honest API-gap states.
 * Stage 4 (F35–F44) adds public discovery and the Volunteer journey.
 * Stage 5 (F45–F62) adds the staff, Admin, notification and profile workspace screens.
 */
export const routes: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./Layout/public-layout/public-layout.component').then((m) => m.PublicLayout),
    data: { breadcrumb: 'Public site' },
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'VolunteerHub · Home',
        data: { breadcrumb: 'Home' },
        loadComponent: () => import('./Pages/home/home.component').then((m) => m.HomeComponent),
      },
      {
        path: 'events',
        title: 'VolunteerHub · Events',
        data: { breadcrumb: 'Events' },
        loadComponent: () =>
          import('./Pages/events/events.component').then((m) => m.EventsComponent),
      },
      {
        path: 'events/:id',
        title: 'VolunteerHub · Event details',
        data: { breadcrumb: 'Event details' },
        loadComponent: () =>
          import('./Pages/event-details/event-details.component').then(
            (m) => m.EventDetailsComponent,
          ),
      },
      {
        path: 'about',
        title: 'VolunteerHub · How it works',
        data: { breadcrumb: 'How it works' },
        loadComponent: () => import('./Pages/about/about.component').then((m) => m.AboutComponent),
      },
      {
        path: 'contact',
        title: 'VolunteerHub · Contact us',
        data: { breadcrumb: 'Contact us' },
        loadComponent: () =>
          import('./Pages/contact/contact.component').then((m) => m.ContactComponent),
      },
      {
        path: 'auth/login',
        title: 'VolunteerHub · Sign in',
        data: { breadcrumb: 'Sign in', register: false },
        loadComponent: () => import('./Pages/auth/auth.component').then((m) => m.AuthComponent),
      },
      {
        path: 'auth/register',
        title: 'VolunteerHub · Register',
        data: { breadcrumb: 'Register', register: true },
        loadComponent: () => import('./Pages/auth/auth.component').then((m) => m.AuthComponent),
      },
      {
        path: 'auth/forgot-password',
        title: 'VolunteerHub · Forgot password',
        data: { breadcrumb: 'Forgot password' },
        loadComponent: () =>
          import('./Pages/forgot-password/forgot-password/forgot-password').then(
            (m) => m.ForgotPasswordComponent,
          ),
      },
      {
        path: 'auth/reset-password',
        title: 'VolunteerHub · Reset password',
        data: { breadcrumb: 'Reset password' },
        loadComponent: () =>
          import('./Pages/reset-password/reset-password/reset-password').then(
            (m) => m.ResetPasswordComponent,
          ),
      },
    ],
  },
  {
    path: 'access-denied',
    title: 'VolunteerHub · Access denied',
    data: { breadcrumb: 'Access denied' },
    loadComponent: () =>
      import('./Pages/access-denied/access-denied.component').then((m) => m.AccessDeniedComponent),
  },
  {
    path: 'dashboard',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./Layout/dashboard-layout/dashboard-layout.component').then(
        (m) => m.DashboardLayoutComponent,
      ),
    data: { breadcrumb: 'Workspace' },
    children: [
      {
        path: 'coordinator',
        canActivate: [roleGuard('Coordinator', 'Admin')],
        data: { breadcrumb: 'Coordinator', breadcrumbLink: false },
        loadChildren: () =>
          import('./Pages/coordinator/coordinator.routes').then((m) => m.coordinatorRoutes),
      },
      {
        path: 'admin',
        canActivate: [roleGuard('Admin')],
        data: { breadcrumb: 'Admin', breadcrumbLink: false },
        loadChildren: () => import('./Pages/admin/admin.routes').then((m) => m.adminRoutes),
      },
      {
        // The screens every role can open; kept out of the first download of the public site.
        path: '',
        data: { breadcrumb: '' },
        loadChildren: () => import('./Pages/workspace.routes').then((m) => m.workspaceRoutes),
      },
      {
        path: '**',
        title: 'VolunteerHub · Not found',
        data: { breadcrumb: 'Not found' },
        loadComponent: () =>
          import('./Pages/not-found/not-found.component').then((m) => m.NotFoundComponent),
      },
    ],
  },
  // F44: ShiftQrService encodes /check-in?shift=&token=. A relative redirect keeps the query string.
  { path: 'check-in', redirectTo: 'dashboard/check-in', pathMatch: 'full' },
  { path: 'workspace', redirectTo: 'dashboard', pathMatch: 'full' },
  {
    path: '**',
    title: 'VolunteerHub · Not found',
    data: { breadcrumb: 'Not found' },
    loadComponent: () =>
      import('./Pages/not-found/not-found.component').then((m) => m.NotFoundComponent),
  },
];
