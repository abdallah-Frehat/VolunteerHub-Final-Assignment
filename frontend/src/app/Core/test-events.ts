import { EventResponseDto, MyShiftItemDto, ShiftResponseDto } from '../Models';

/** EventResponseDto-shaped fixtures for unit tests only; never imported by application code. */
export function testShift(overrides: Partial<ShiftResponseDto> = {}): ShiftResponseDto {
  return {
    id: 7,
    eventId: 42,
    title: 'Morning crew',
    startTime: '2099-03-01T08:00:00Z',
    endTime: '2099-03-01T12:00:00Z',
    capacity: 5,
    approvedSignups: 2,
    placesLeft: 3,
    ...overrides,
  };
}

export function testEvent(overrides: Partial<EventResponseDto> = {}): EventResponseDto {
  return {
    id: 42,
    title: 'Spring clean-up',
    description: 'Clean the park together.',
    location: 'City park',
    city: 'Amman',
    startDate: '2099-03-01T07:00:00Z',
    endDate: '2099-03-01T15:00:00Z',
    coverImageUrl: null,
    status: 'Published',
    createdAt: '2026-01-01T00:00:00Z',
    coordinatorId: 2,
    requiredSkills: [],
    shifts: [],
    ...overrides,
  };
}

export function testMyShift(overrides: Partial<MyShiftItemDto> = {}): MyShiftItemDto {
  return {
    shiftSignupId: 11,
    userId: 7,
    shiftId: 7,
    shiftTitle: 'Morning crew',
    shiftStartTime: '2099-03-01T08:00:00Z',
    shiftEndTime: '2099-03-01T12:00:00Z',
    eventId: 42,
    eventTitle: 'Spring clean-up',
    eventLocation: 'City park',
    eventCity: 'Amman',
    status: 'Pending',
    signedUpAt: '2026-12-01T10:00:00Z',
    decisionReason: null,
    capacity: 5,
    approvedSignups: 2,
    placesLeft: 3,
    ...overrides,
  };
}
