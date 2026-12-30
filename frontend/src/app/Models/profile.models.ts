import type { SkillResponseDto } from './skill.models';

/** VolunteerProfileResponseDto, UpdateVolunteerProfileDto, SelectVolunteerSkillsRequestDto. */
export interface VolunteerProfileResponseDto {
  id: number;
  city: string | null;
  dateOfBirth: string | null;
  bio: string | null;
  totalHours: number;
  photoUrl: string | null;
  skills: SkillResponseDto[];
}

export interface UpdateVolunteerProfileDto {
  city: string | null;
  dateOfBirth: string | null;
  bio: string | null;
}

export interface SelectVolunteerSkillsRequestDto {
  skillIds: number[] | null;
}

/** AttendedShiftHistoryItemDto / VolunteerHoursHistoryResponseDto. */
export interface AttendedShiftHistoryItemDto {
  shiftSignupId: number;
  shiftId: number;
  shiftTitle: string;
  eventId: number;
  eventTitle: string;
  shiftStartTime: string;
  shiftEndTime: string;
  checkInTime: string | null;
  hoursCredited: number;
  status: string;
}

export interface VolunteerHoursHistoryResponseDto {
  totalCreditedHours: number;
  attendedShiftsCount: number;
  attendedShifts: AttendedShiftHistoryItemDto[];
}

/** ProfilePhotoUploadDto / ProfilePhotoResponseDto from FileUpoldeController.cs. */
export interface ProfilePhotoResponseDto {
  photoUrl: string;
}
