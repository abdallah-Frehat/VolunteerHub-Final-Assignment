import { EventResponseDto, EventStatus, Role } from '../Models';

/** Mirrors EventOwnershipGuard: an Admin manages every event, a Coordinator only their own. */
export function canManageEvent(
  event: Pick<EventResponseDto, 'coordinatorId'>,
  role: Role | null,
  userId: number | null,
): boolean {
  return role === 'Admin' || (role === 'Coordinator' && event.coordinatorId === userId);
}

/** The API refuses edits of Completed and Cancelled events. */
export function isEditableStatus(status: EventStatus): boolean {
  return status === 'Draft' || status === 'Published';
}
