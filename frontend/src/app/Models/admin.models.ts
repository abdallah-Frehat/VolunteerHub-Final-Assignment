import type { Role } from './role.models';

/** AdminUsersDto.cs and AssignDto.cs. */
export interface AdminUserListItemDto {
  id: number;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  roleName: Role;
  isActive: boolean;
  createdAt: string;
}

export interface AssignUserRoleRequestDto {
  roleName: Role;
}

export interface AssignUserRoleResponseDto {
  userId: number;
  fullName: string;
  email: string;
  newRole: Role;
  updatedByAdminId: number;
}

export interface UpdateUserActiveStatusRequestDto {
  isActive: boolean;
}
