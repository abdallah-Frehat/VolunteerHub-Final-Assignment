/** Skill DTOs from Skills/SkillDtos.cs. */
export interface SkillResponseDto {
  id: number;
  name: string;
}

export interface CreateSkillRequestDto {
  name: string;
}

export type UpdateSkillRequestDto = CreateSkillRequestDto;
