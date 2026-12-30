import { EventStatus, ShiftResponseDto, SignupStatus } from '../Models';

/** F39: why a shift cannot be requested, derived only from backend-provided values. */
export type ShiftAvailability = 'available' | 'not-published' | 'started' | 'full';

/**
 * Mirrors the checks in ShiftService.SignUpAsync (Published, not started, places left) to decide
 * whether an action is offered. The backend stays the authority when the request is sent.
 */
export function shiftAvailability(
  eventStatus: EventStatus,
  shift: Pick<ShiftResponseDto, 'startTime' | 'placesLeft'>,
  now: number,
): ShiftAvailability {
  if (eventStatus !== 'Published') return 'not-published';
  if (!(Date.parse(shift.startTime) > now)) return 'started';
  return shift.placesLeft > 0 ? 'available' : 'full';
}

export const SHIFT_UNAVAILABLE_REASON: Record<Exclude<ShiftAvailability, 'available'>, string> = {
  'not-published': 'This event is not open for requests.',
  started: 'This shift has already started.',
  full: 'All places are filled.',
};

/**
 * F42: ShiftSignupStateMachine lets only Pending and Approved become Cancelled, and a started shift is
 * always past the 24-hour cutoff. The cutoff itself is left to the API, which explains a late request.
 */
export function isCancellable(status: SignupStatus, shiftStartTime: string, now: number): boolean {
  return (status === 'Pending' || status === 'Approved') && Date.parse(shiftStartTime) > now;
}
