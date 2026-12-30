import type { QueryRecord } from './common.models';

export type EventStatus = 'Draft' | 'Published' | 'Completed' | 'Cancelled';
export type SortDirection = 'asc' | 'desc';

/** EventSkillDto from EventSkillDto.cs. */
export interface EventSkillDto {
  id: number;
  name: string;
}

/** ShiftResponseDto from Shifts/ShiftDtos.cs (ApprovedSignups, PlacesLeft). */
export interface ShiftResponseDto {
  id: number;
  eventId: number;
  title: string;
  startTime: string;
  endTime: string;
  capacity: number;
  approvedSignups: number;
  placesLeft: number;
}

/** CreateShiftRequestDto / UpdateShiftRequestDto from Shifts/ShiftDtos.cs. */
export interface CreateShiftRequestDto {
  startTime: string;
  endTime: string;
  capacity: number;
  title?: string | null;
}

export type UpdateShiftRequestDto = CreateShiftRequestDto;

/** EventResponseDto from EventResponseDto.cs; shifts are embedded, no standalone list route. */
export interface EventResponseDto {
  id: number;
  title: string;
  description: string;
  location: string;
  city: string;
  startDate: string;
  endDate: string;
  coverImageUrl: string | null;
  /** Sent only to the staff who manage the event. */
  groupLink?: string | null;
  status: EventStatus;
  createdAt: string;
  coordinatorId: number;
  /** Not sent by every version of the API; the pages leave the coordinator out without it. */
  coordinatorName?: string | null;
  requiredSkills: EventSkillDto[];
  shifts: ShiftResponseDto[];
}

/** CreateEventRequestDto from CreateEventRequestDto.cs. */
export interface CreateEventRequestDto {
  title: string;
  description: string;
  location: string;
  city: string;
  startDate: string;
  endDate: string;
  coverImageUrl?: string | null;
  groupLink?: string | null;
  requiredSkillIds: number[];
}

/** UpdateEventRequestDto from UpdateEventRequestDto.cs. */
export interface UpdateEventRequestDto extends CreateEventRequestDto {
  status?: EventStatus | null;
}

/** Exact query names accepted by GET /api/events in EventsController.cs. */
/** EventCoverImageResponseDto from EventCoverImagesController.cs. */
export interface EventCoverImageResponseDto {
  imageUrl: string;
}

export interface EventQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  city?: string;
  skillId?: number;
  fromDate?: string;
  toDate?: string;
  sortBy?: string;
  sortDir?: SortDirection | string;
  status?: EventStatus;
  /** Staff only (401 / 403 otherwise): a Coordinator's own events, or every event for an Admin. */
  mine?: boolean;
}

export type EventHttpQuery = QueryRecord;
