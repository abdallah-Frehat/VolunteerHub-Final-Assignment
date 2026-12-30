/**
 * F27 / F33: single environment configuration for the API base and credential mode.
 *
 * CORS decision (F33) — same-origin only:
 * - The backend (VolunteerHub.API/Program.cs) has no CORS policy configured.
 * - The browser calls the relative '/api' base on the same origin; in development
 *   Angular's proxy.conf.json forwards '/api' to the backend HTTP launch profile.
 * - credentialsMode is explicitly 'same-origin' on every ApiClient request, so no
 *   cross-site cookies or wildcard-origin credentials are ever sent.
 * - Rejected unsafe option: Access-Control-Allow-Origin '*' combined with
 *   credentials/include (browsers forbid it and it weakens session security).
 * - If a separate front-end origin is ever required, add explicit allowed origins
 *   on the backend and set apiBaseUrl to that origin — never '*' with credentials.
 * - Record this decision in the F70 root README update by the team.
 */
export const environment = {
  apiBaseUrl: '/api',
  credentialsMode: 'same-origin' as RequestCredentials,
  proxyTarget: 'http://localhost:5216',
  corsDecision: 'same-origin' as const,
} as const;
