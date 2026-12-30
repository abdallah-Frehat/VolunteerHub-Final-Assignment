/** Volunteer DTOs from Volunteers/VolunteerDtos.cs. */
export interface VolunteerListItemDto {
  userId: number;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  city: string | null;
  totalHours: number;
  isActive: boolean;
}

export interface VolunteerSkillDto {
  id: number;
  name: string;
}

export interface VolunteerDetailDto extends VolunteerListItemDto {
  photoUrl: string | null;
  createdAt: string;
  dateOfBirth: string | null;
  bio: string | null;
  skills: VolunteerSkillDto[];
}
