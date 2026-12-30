/** Local UI types for Stage 1/2 demonstrations only.
 *  These are NOT backend DTOs and must never be presented as real VolunteerHub data. */

export type ToastType = 'success' | 'error' | 'info' | 'warning';

export interface Toast {
  id: number;
  type: ToastType;
  title: string;
  message: string;
}

export type UiStatus = 'Draft' | 'Published' | 'Pending' | 'Approved' | 'Cancelled';

export interface ShowcaseShift {
  id: number;
  title: string;
  start: string;
  status: UiStatus;
  durationHours: number;
}

export interface ShowcaseSignup {
  id: number;
  volunteer: string;
  shift: string;
  status: UiStatus;
}
