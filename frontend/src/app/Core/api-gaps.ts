/**
 * F34: verified API-gap register comparing the final-project brief with the
 * inspected VolunteerHub.API controllers, DTOs and AuthorizationMatrix.cs.
 *
 * No DemoStore, fabricated rows or silent omissions are used for any gap.
 * Owners are cross-team roles, not invented backend endpoints.
 */
export type GapOwner = 'Backend team' | 'Backend + Frontend teams' | 'Frontend team';
export type GapResolution =
  | 'Endpoint required'
  | 'Backend extension required'
  | 'Scope change required'
  | 'Not a gap — browser export';

export interface ApiGap {
  readonly id: string;
  readonly title: string;
  readonly briefExpectation: string;
  readonly verifiedBackendState: string;
  readonly requiredFrontendData: string;
  readonly owner: GapOwner;
  readonly resolution: GapResolution;
  readonly affectedMissions: readonly string[];
  readonly decision: string;
}

export const API_GAPS: readonly ApiGap[] = [
  {
    id: 'auth-me',
    title: 'Current-user profile endpoint',
    briefExpectation: 'GET /api/auth/me to rehydrate the current account and role.',
    verifiedBackendState:
      'AuthController exposes only POST /api/auth/login and POST /api/auth/register (plus POST /api/auth/logout for the Hangfire cookie). No /api/auth/me exists.',
    requiredFrontendData: 'User id, email, full name and role for the current Bearer token.',
    owner: 'Backend team',
    resolution: 'Backend extension required',
    affectedMissions: ['F28', 'F31'],
    decision:
      'Derive role and user id from the JWT claims returned by login, and store Token and ExpiresAt in SessionService. Refresh re-authenticates via login instead of fabricating a /me response.',
  },
  {
    id: 'volunteer-dashboard',
    title: 'Volunteer dashboard support',
    briefExpectation: 'Volunteer-scoped dashboard KPIs and charts.',
    verifiedBackendState:
      'DashboardController endpoints are EventStaff-only (Coordinator scoped to own events via coordinatorId, Admin global). No Volunteer dashboard endpoint exists.',
    requiredFrontendData: 'Volunteer-scoped hours, upcoming shifts and attendance summary.',
    owner: 'Backend + Frontend teams',
    resolution: 'Scope change required',
    affectedMissions: ['F45', 'F46', 'F47'],
    decision:
      'Never call dashboard KPI/chart endpoints with a Volunteer session; show only the permitted profile/history views until an agreed Volunteer scope exists.',
  },
  {
    id: 'audit-log',
    title: 'Admin audit log entity and list endpoint',
    briefExpectation:
      'Admin-only paginated AuditLog list with user, action and date-range filters covering role changes, deactivation, event publish/cancel, signup decisions and manual attendance.',
    verifiedBackendState:
      'No AuditLog entity, DTO or list endpoint exists in VolunteerHub.Core or VolunteerHub.API.',
    requiredFrontendData:
      'Entry id, actor/user, action, timestamp, target and details, with server-side filters and pagination.',
    owner: 'Backend team',
    resolution: 'Endpoint required',
    affectedMissions: ['F74'],
    decision:
      'Keep optional F74 blocked and display no fabricated audit entries until the Admin-only contract is verified.',
  },
  {
    id: 'report-export',
    title: 'Excel / PDF file export endpoint',
    briefExpectation: 'Downloadable Excel or PDF hours report for a selected date range.',
    verifiedBackendState:
      'GET /api/reports/volunteer-hours?from=&to= returns JSON rows (VolunteerId, FullName, Email, ShiftsAttended, TotalHours) for browser-side export.',
    requiredFrontendData:
      'JSON rows from the verified report endpoint plus an Angular export library.',
    owner: 'Frontend team',
    resolution: 'Not a gap — browser export',
    affectedMissions: ['F56'],
    decision:
      'Generate the Excel/PDF file in the browser from the verified JSON response per F56; no backend file endpoint is required.',
  },
  {
    id: 'public-skills',
    title: 'Anonymous skill list for public filters',
    briefExpectation:
      'Anonymous visitors can filter GET /api/events by skillId using the full skill list.',
    verifiedBackendState:
      'GET /api/events accepts skillId anonymously, but GET /api/skills requires the AuthenticatedUser policy.',
    requiredFrontendData: 'Skill id and name for every skill, readable without a session.',
    owner: 'Backend team',
    resolution: 'Backend extension required',
    affectedMissions: ['F35'],
    decision:
      'Signed-in users get the full list. Anonymous visitors choose from RequiredSkills on events the API already returned; no skill names are hardcoded.',
  },
];

export function findApiGap(id: string): ApiGap | undefined {
  return API_GAPS.find((gap) => gap.id === id);
}
