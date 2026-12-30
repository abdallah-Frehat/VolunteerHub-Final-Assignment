/** Role names from VolunteerHub.Core/Enums/Enums.cs and AuthorizationMatrix.cs. */
export type Role = 'Volunteer' | 'Coordinator' | 'Admin';

export const ROLES: readonly Role[] = ['Volunteer', 'Coordinator', 'Admin'];

export function isRole(value: unknown): value is Role {
  return typeof value === 'string' && (ROLES as readonly string[]).includes(value);
}
