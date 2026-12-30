import { Routes } from '@angular/router';

/** F24 nested staff section with the F48–F56 screens. */
export const coordinatorRoutes: Routes = [
  {
    path: 'events',
    title: 'VolunteerHub · Manage events',
    data: { breadcrumb: 'Manage events' },
    loadComponent: () =>
      import('../manage-events/manage-events.component').then((m) => m.ManageEventsComponent),
  },
  {
    path: 'events/new',
    title: 'VolunteerHub · Create event',
    data: { breadcrumb: 'Create event' },
    loadComponent: () =>
      import('../event-form/event-form.component').then((m) => m.EventFormComponent),
  },
  {
    path: 'events/:id',
    title: 'VolunteerHub · Event',
    data: { breadcrumb: 'Event' },
    loadComponent: () =>
      import('../manage-event/manage-event.component').then((m) => m.ManageEventComponent),
  },
  {
    path: 'events/:id/edit',
    title: 'VolunteerHub · Edit event',
    data: { breadcrumb: 'Edit event' },
    loadComponent: () =>
      import('../event-form/event-form.component').then((m) => m.EventFormComponent),
  },
  {
    path: 'events/:eventId/shifts/new',
    title: 'VolunteerHub · Add shift',
    data: { breadcrumb: 'Add shift' },
    loadComponent: () =>
      import('../shift-form/shift-form.component').then((m) => m.ShiftFormComponent),
  },
  {
    path: 'events/:eventId/shifts/:shiftId/edit',
    title: 'VolunteerHub · Edit shift',
    data: { breadcrumb: 'Edit shift' },
    loadComponent: () =>
      import('../shift-form/shift-form.component').then((m) => m.ShiftFormComponent),
  },
  {
    path: 'signups',
    title: 'VolunteerHub · Volunteer requests',
    data: { breadcrumb: 'Volunteer requests' },
    loadComponent: () =>
      import('../signup-queue/signup-queue.component').then((m) => m.SignupQueueComponent),
  },
  {
    path: 'attendance',
    title: 'VolunteerHub · Attendance report',
    data: { breadcrumb: 'Attendance report', mode: 'report' },
    loadComponent: () =>
      import('../attendance/attendance.component').then((m) => m.AttendanceComponent),
  },
  {
    path: 'qr-code',
    title: 'VolunteerHub · Take QR code',
    data: { breadcrumb: 'Take QR code', mode: 'qr' },
    loadComponent: () =>
      import('../attendance/attendance.component').then((m) => m.AttendanceComponent),
  },
  {
    path: 'volunteers',
    title: 'VolunteerHub · Volunteer directory',
    data: { breadcrumb: 'Volunteer directory' },
    loadComponent: () =>
      import('../volunteer-directory/volunteer-directory.component').then(
        (m) => m.VolunteerDirectoryComponent,
      ),
  },
  {
    path: 'reports',
    title: 'VolunteerHub · Hours report',
    data: { breadcrumb: 'Hours report' },
    loadComponent: () =>
      import('../hours-report/hours-report.component').then((m) => m.HoursReportComponent),
  },
];
