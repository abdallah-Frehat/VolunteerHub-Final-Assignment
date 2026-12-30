import type { EventStatus } from './event.models';

export type SignupStatus =
  'Pending' | 'Approved' | 'Rejected' | 'Cancelled' | 'Attended' | 'NoShow';

/** ShiftSignupResponseDto from Shifts/ShiftSignupDtos.cs. */
export interface ShiftSignupResponseDto {
  id: number;
  shiftId: number;
  userId: number;
  status: SignupStatus;
  signedUpAt: string;
  decisionReason: string | null;
}

/** MyShiftItemDto from Shifts/MyShiftsDtos.cs: one signup of the current Volunteer. */
export interface MyShiftItemDto {
  shiftSignupId: number;
  userId: number;
  shiftId: number;
  shiftTitle: string;
  shiftStartTime: string;
  shiftEndTime: string;
  eventId: number;
  eventTitle: string;
  eventLocation: string;
  eventCity: string;
  status: SignupStatus;
  signedUpAt: string;
  decisionReason: string | null;
  capacity: number;
  approvedSignups: number;
  placesLeft: number;
  /** The event's chat group; empty until the sign-up is approved. */
  groupLink?: string | null;
}

/** GET /api/me/shifts filters: inclusive UTC calendar days (yyyy-MM-dd) on the shift start time. */
export interface MyShiftsQuery {
  from?: string;
  to?: string;
}

/** RejectSignupRequestDto from Shifts/ShiftSignupDtos.cs. */
export interface RejectSignupRequestDto {
  reason?: string | null;
}

/** ShiftRosterEntryDto from Shifts/ShiftRosterEntryDto.cs: one sign-up of a shift, for its staff. */
export interface ShiftRosterEntryDto {
  signupId: number;
  volunteerId: number;
  fullName: string;
  status: SignupStatus;
  signedUpAt: string;
  checkInTime: string | null;
  hoursCredited: number;
  shiftId: number;
  shiftTitle: string;
  shiftStartTime: string;
  shiftEndTime: string;
}

/** ShiftCheckInDtos.cs — QR self check-in and staff manual check-in. */
export interface ShiftCheckInRequest {
  token: string;
}

export interface ShiftCheckInResponse {
  shiftId: number;
  signupId: number;
  checkInTime: string;
  hoursCredited: number;
  message: string;
}

export interface ManualCheckInRequest {
  volunteerId: number;
}

/** EventWithPendingSignupsDto from Shifts/SignupRequestDtos.cs: a Published event with open requests. */
export interface EventWithPendingSignupsDto {
  eventId: number;
  eventTitle: string;
  eventStartDate: string;
  pendingSignups: number;
}

/** SignupRequestDto from Shifts/SignupRequestDtos.cs: one sign-up with what staff need to decide. */
export interface SignupRequestDto {
  signupId: number;
  status: SignupStatus;
  signedUpAt: string;
  decisionReason: string | null;
  volunteerId: number;
  volunteerName: string;
  volunteerEmail: string;
  volunteerSkills: string[];
  eventId: number;
  eventTitle: string;
  eventStatus: EventStatus;
  shiftId: number;
  shiftTitle: string;
  shiftStartTime: string;
  shiftEndTime: string;
  capacity: number;
  placesLeft: number;
}

export interface SignupRequestsQuery {
  status?: SignupStatus;
  eventId?: number;
  page?: number;
  pageSize?: number;
}
