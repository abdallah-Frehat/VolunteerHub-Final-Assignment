# VolunteerHub

## Final assignment: user authentication

**Student:** Abdallah Frehat

Register, Login, Forgot password, a protected page and Logout, built inside the existing VolunteerHub project.

**Technologies:** Angular 22, TypeScript and Bootstrap 5 (frontend); ASP.NET Core Web API on .NET 10, EF Core, FluentValidation, BCrypt, JWT, Hangfire and MailKit (backend); PostgreSQL (database).

| Page | Address | What it does |
|---|---|---|
| Register | `/auth/register` | Checks the form in the browser and again in the API, refuses an email that is already registered, and stores only a BCrypt hash of the password. A 6-digit code sent by email confirms the address, then the user is signed in. |
| Login | `/auth/login` | Returns a JWT. The answer is "Invalid email or password" whether the email or the password is wrong. |
| Forgot password | `/auth/forgot-password` | Gives the same answer whether or not the email is registered, and emails a link to registered users. |
| Reset password | `/auth/reset-password?token=...` | The link works once and expires after 15 minutes. Only a SHA-256 hash of its token is stored. |
| Protected page | `/dashboard` | Shows the user's name and a Logout button. Visitors are sent to Login, and the API answers 401 without a valid token. |

### Quick start

1. Install the [prerequisites](#prerequisites) and set the [configuration values](#2-configure-application-settings-no-secrets-in-git).
2. Start the API, from the repository root:
   ```bash
   dotnet run --project backend/VolunteerHub.API --launch-profile https
   ```
3. Start the frontend, in a second terminal:
   ```bash
   cd frontend
   npm ci
   npm start
   ```
4. Open <http://localhost:4200>.

---

## About the project

VolunteerHub is an Angular web application with an ASP.NET Core Web API for managing volunteer events, shifts, sign-ups, attendance, in-app notifications, and supporting background-email infrastructure. It is being built for the VolunteerHub final-project brief (Dalil Academy / Software Beyond Borders) as a backend-first system using Clean Architecture-style layering.

## Project status (current implementation)

This README documents the **current repository state** (not the full planned brief). Where the brief/roadmap describes features that are not yet implemented or not yet wired end-to-end, this README calls that out explicitly.

Implemented (verified in code):
- Angular frontend: public pages, the authentication pages, and a workspace for each role.
- JWT authentication (register, email verification, login, forgot/reset password, logout) and role-based authorization.
- Admin user management (list/search/filter, assign role, activate/deactivate).
- Volunteer profile (view/update own profile, select skills, upload profile photo, hours/history).
- Skills CRUD (admin-managed) and skill listing.
- Events (create/update/publish/cancel/delete, public visible listing with filters/pagination/sorting, details).
- Shifts (create/update under events, capacity/time rules in service layer).
- Shift sign-up workflow (sign up, pending queue, approve/reject, volunteer cancel) with central state machine.
- QR attendance flow (coordinator/Admin QR generation, volunteer QR check-in, manual check-in) with hour crediting.
- In-app notifications (list, unread count, mark read / mark all read) and notification dispatch for key signup/event lifecycle cases.
- Email service foundation (M89-M91): Core email contract + MailKit SMTP implementation + typed/validated SMTP settings. Approval email is now enqueued from the approval workflow via Hangfire (`SignupEmailJob`), but FR-23 is still partial (not all notification types/workflows are email-integrated end-to-end).
- Hangfire configured with PostgreSQL storage and an Admin-protected `/hangfire` dashboard (M92), with recurring/delayed business jobs wired in Program.cs (M95-M97) and Admin manual-trigger endpoints (M98).
- Dashboard KPIs/charts endpoints for Event Staff (M99-M102/FR-25): active volunteers, upcoming events, hours this month, attendance rate, monthly hours chart, attendance-per-event chart.
- Volunteer hours report endpoint for Event Staff (FR-26/reporting foundation): volunteer hours rows with required `from`/`to` date range.
- EF Core migrations and startup database migration + seed data.

Not yet implemented / not verified in this repository:
- Full FR-23 coverage beyond approval-email enqueue path (e.g., broader notification/workflow email coverage) and full production-email verification.
- Report export (CSV/PDF) / FR-27-FR-28 reporting scope beyond the implemented volunteer-hours JSON report endpoint.

## Problem and users

Charities often coordinate events through chats/spreadsheets, which makes it hard to track who signed up, who attended, and how many hours volunteers contributed. VolunteerHub targets:

- **Admin**: manages users/roles/skills and platform oversight.
- **Coordinator**: creates/manages own events and shifts, reviews sign-ups, manages attendance.
- **Volunteer**: registers, manages profile/skills, signs up for shifts, checks in, views own hours/history and notifications.
- **Visitor (anonymous)**: can browse published events and view event details (public endpoints only).

## Main features (implemented)

### Accounts and authentication
- Register as a volunteer (`POST /api/Auth/register`).
- Confirm the email address with a 6-digit code (`POST /api/Auth/verify-email`, `POST /api/Auth/resend-verification`).
- Login with email/password and receive JWT (`POST /api/Auth/login`).
- Ask for a password reset link (`POST /api/Auth/forgot-password`) and choose a new password with it (`POST /api/Auth/reset-password`).
- Protected endpoints require valid JWT (`401` for missing/invalid auth; `403` for forbidden role/ownership cases).
- Deactivated users cannot log in.

### User/role administration (Admin)
- List users with search/role/isActive filters and pagination.
- Assign user role.
- Activate/deactivate user account.

### Volunteer profile
- Get/update own profile.
- Select/replace own skills.
- Upload own profile photo (multipart form upload).
- View own total credited hours and attended-shift history.

### Skills
- Authenticated users can list/read skills.
- Admin can create/update/delete skills.

### Events and shifts
- Event staff (Admin/Coordinator) can create, update, publish, cancel, and delete events (ownership enforced for coordinators).
- Public/anonymous can list visible events and view event details.
- Event listing supports pagination + filters (`search`, `city`, `skillId`, `fromDate`, `toDate`) and sorting (`sortBy`, `sortDir`).
- Event staff can create/update shifts for an event.
- Shift creation/update validates event/shift constraints (e.g., shift within event dates; capacity not below approved count on update).

### Sign-up lifecycle
- Volunteer can sign up for a shift (creates `Pending` signup).
- Coordinator/Admin can view pending sign-ups for an event and approve/reject (optional reason).
- Volunteer can cancel own sign-up (service enforces ownership and 24-hour rule).
- Central signup state machine enforces allowed transitions.

### Attendance / QR check-in
- Coordinator/Admin can request a shift QR PNG (ownership enforced; Admin bypass).
- QR token rotates (30-second expiry; previous token accepted briefly for grace window).
- Volunteer can check in by QR token (approved signup, valid token/window checks).
- Coordinator/Admin can manually check in a volunteer for a shift.
- Successful check-in marks signup `Attended` and credits hours.

### Notifications (in-app)
- List current user's notifications (paged), newest-first.
- Get unread count.
- Mark one notification as read / mark all as read.
- Notification dispatch is wired for signup/event scenarios in service flows (new signup, approved, rejected, event cancelled). Reminder dispatch is now wired through Hangfire delayed jobs (see Background jobs section).

### Email/SMTP foundation (partially integrated)
- `IEmailService` contract in Core (no MailKit dependency in Core).
- `MailKitEmailService` in Infra uses MailKit/MimeKit SMTP client.
- `SmtpSettings` validated on startup (fail-fast options validation).
- `SignupEmailJob` exists for approval-email sending and is now enqueued from the approval workflow (`NotificationDispatcher` / signup approval path). Broader FR-23 email coverage is still partial.

### Dashboard and reports (Event Staff)
- Dashboard KPIs: active volunteers (last 90 days, attended check-ins), upcoming events (next 30 days, published), hours credited this month, attendance rate (last 30 days, attended / (attended + no-show + approved)).
- Dashboard charts: hours per month (last 6 months, zero-filled) and attendance per event (top events by signup count).
- Volunteer-hours report: returns rows (`VolunteerId`, `FullName`, `Email`, `ShiftsAttended`, `TotalHours`) for attended signups in a required `from`/`to` date range.
- Coordinator access is scoped to their own events; Admin sees global data.

### Background jobs (Hangfire)
- `ShiftReminderJob` is scheduled as a Hangfire delayed job (24 hours before shift start) when a signup is approved; it skips missing/non-approved/past shifts and writes an in-app reminder notification.
- Recurring jobs are registered at startup: nightly no-show marking (`0 5 * * *` UTC) and nightly event completion (`0 10 * * *` UTC).
- Admin manual trigger endpoints exist for demo/testing (`/api/admin/jobs/mark-noshows`, `/api/admin/jobs/complete-events`).

## User roles and permissions (actual implementation)

Authorization is enforced by JWT + ASP.NET policies and service-level ownership checks (not UI-only).

| Action (implemented) | Visitor | Volunteer | Coordinator | Admin |
|---|---:|---:|---:|---:|
| Register / login | Yes | Yes | Yes | Yes |
| Browse visible events / view event details | Yes (published visibility rules apply) | Yes | Yes | Yes |
| View/update own profile | No | Yes (authenticated) | Yes (authenticated) | Yes (authenticated) |
| Select own skills / view own hours-history | No | Yes | No (endpoint is Volunteer-only) | No (endpoint is Volunteer-only) |
| Upload own profile photo | No | Yes (authenticated) | Yes (authenticated) | Yes (authenticated) |
| Create/update/publish/cancel/delete events and shifts | No | No | Yes (own events enforced in services/guard) | Yes (all) |
| View pending signups / approve / reject | No | No | Yes (own-event ownership enforced) | Yes |
| Request shift QR / manual check-in | No | No | Yes (own-event ownership enforced) | Yes |
| Sign up for shift | No | Yes | No | No |
| Cancel own signup | No | Yes (own signup; 24h rule) | Yes only for own authenticated signup if applicable by ownership rule | Yes only for own authenticated signup if applicable by ownership rule |
| View volunteers list/details | No | No | Yes (scoped to volunteers with signups in coordinator-owned events) | Yes |
| Manage skills CRUD | No | No (read only) | No (read only) | Yes |
| Manage users / assign roles / activate-deactivate | No | No | No | Yes |
| View own notifications | No | Yes | Yes | Yes |
| View dashboard KPIs/charts (`/api/dashboard/*`) | No | No | Yes (own events scope) | Yes (global) |
| View volunteer-hours report (`/api/reports/volunteer-hours`) | No | No | Yes (own events scope) | Yes (global) |
| Trigger admin background jobs (`/api/admin/jobs/*`) | No | No | No | Yes |
| Hangfire dashboard `/hangfire` | No | No | No | Yes |

Notes:
- "Own event" checks are enforced in services/guards (e.g. `EventOwnershipGuard`, event/shift service checks) using JWT claims (`NameIdentifier`, `Role`) from `ICurrentUser`; IDs/roles are not trusted from request body for ownership decisions.
- Some brief permissions are broader than current endpoint policies (for example, profile/history endpoints are authenticated/volunteer-specific as implemented). This README reflects actual behavior.

## Technology stack (verified)

**Backend**
- .NET `net10.0` (all projects target `net10.0`; `backend/global.json` pins SDK `10.0.302` with `rollForward: latestFeature`)
- ASP.NET Core Web API
- EF Core `10.0.15` + Npgsql provider (`Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.3`)
- JWT auth (`Microsoft.AspNetCore.Authentication.JwtBearer` `10.0.16`)
- Swagger / Swashbuckle (`Swashbuckle.AspNetCore` `10.0.1`) with JWT Authorize support
- FluentValidation (`12.2.0`)
- Hangfire (`Hangfire.AspNetCore` `1.8.25`, `Hangfire.PostgreSql` `1.21.1`)
- MailKit (`4.18.2`) / MimeKit (transitive)
- QRCoder (`1.9.0`)
- BCrypt (`BCrypt.Net-Next` `4.2.0`)

**Database**
- PostgreSQL (configured via Npgsql connection string)

**Frontend**
- Angular `22.3` (standalone components, signals, reactive forms), TypeScript `6.0`, RxJS `7.8`
- Bootstrap `5.3`

**Tests**
- Backend: xUnit test project (`VolunteerHub.Tests`, `net10.0`)
- Frontend: Vitest, run by the Angular CLI

## Architecture

The backend follows a layered Clean Architecture-style structure:

- **`VolunteerHub.Core`**: domain entities, DTOs, service/repository interfaces, validators, domain exceptions, security abstractions. No MailKit/EF/ASP.NET infrastructure dependencies.
- **`VolunteerHub.Infra`**: EF Core `AppDbContext`, entity configurations, migrations, repositories, service implementations, security implementations (JWT/password hashing), storage/image/QR/email/Hangfire job classes.
- **`VolunteerHub.API`**: controllers, DI composition (`Program.cs`), middleware, authorization policies, current-user adapter, Hangfire dashboard auth filter, Swagger setup.
- **`VolunteerHub.Tests`**: unit/integration-style tests (SQLite/EF/in-memory/HTTP pipeline scenarios depending on test).

```mermaid
flowchart LR
    Web[Angular frontend] --> API
    Client[Swagger / API Consumer] --> API[VolunteerHub.API\nControllers + Middleware + Auth Policies]
    API --> Core[VolunteerHub.Core\nEntities + DTOs + Interfaces + Validators + Domain Rules]
    API --> Infra[VolunteerHub.Infra\nEF Repositories + Services + Security + Email + QR + Storage]
    Infra --> Core
    Infra --> DB[(PostgreSQL)]
    Infra --> SMTP[SMTP / Mailpit test inbox]
    API --> Hangfire[Hangfire Dashboard / Server]
    Hangfire --> DB
```

## Project structure

```text
.
├── README.md
├── docs/
│   ├── erd.png                          # Database diagram
│   └── screenshots/                     # Swagger, Hangfire and pgAdmin screenshots
├── frontend/                            # Angular application
│   ├── proxy.conf.json                  # Sends /api to https://localhost:7169 during development
│   └── src/app/
│       ├── Pages/                       # auth, forgot-password, reset-password, dashboard, ...
│       ├── Services/                    # API client, session, errors
│       └── app.routes.ts                # Routes and guards
└── backend/
    ├── VolunteerHub.slnx                # Solution
    ├── global.json                      # .NET SDK pin
    ├── .config/dotnet-tools.json        # Local dotnet tool manifest (dotnet-ef)
    ├── setup-email.sh                   # Connects the API to a Gmail account
    ├── VolunteerHub.API/                # ASP.NET Core Web API (Program.cs, controllers, middleware, auth)
    ├── VolunteerHub.Core/               # Domain/entities, DTOs, interfaces, validators, exceptions
    ├── VolunteerHub.Infra/              # EF Core, migrations, repositories, services, security, email/QR
    └── VolunteerHub.Tests/              # Automated tests
```

Important API folders/files:
- `backend/VolunteerHub.API/Controllers/` - HTTP endpoints
- `backend/VolunteerHub.API/Middleware/ExceptionHandlingMiddleware.cs` - centralized domain/validation/error mapping
- `backend/VolunteerHub.API/Authorization/AuthorizationPolicies.cs` - role policy names
- `backend/VolunteerHub.API/Security/CurrentUser.cs` - JWT-claims-based current user
- `backend/VolunteerHub.API/Hangfire/AdminDashboardAuthorizationFilter.cs` - Admin-only Hangfire dashboard access
- `backend/VolunteerHub.API/appsettings.Example.json` - safe config template (placeholders/empty secrets)

## Prerequisites

- .NET SDK 10.x (`backend/global.json` pins `10.0.302` with `latestFeature` roll-forward)
- Node.js 22.22.3+, 24.15+ or 26+, with npm
- PostgreSQL (local or remote)
- `dotnet-ef` tool (local manifest included) for migrations/DB commands
- Optional: Docker (useful for running a local Mailpit SMTP test inbox)

## Setup (local)

### 1. Clone and restore

```bash
git clone <your-repo-url>
cd <repository-folder>
dotnet restore backend/VolunteerHub.slnx
```

### 2. Configure application settings (no secrets in git)

The API reads configuration from `backend/VolunteerHub.API/appsettings.json`, environment-specific appsettings, user-secrets, and environment variables.

Use `backend/VolunteerHub.API/appsettings.Example.json` as the template. **Do not commit real secrets**.

Required keys (minimum practical setup):
- `ConnectionStrings:DefaultConnection` (PostgreSQL)
- `Jwt:Key` (secret)
- `Jwt:Issuer`
- `Jwt:Audience`
- `Jwt:ExpiresInHours`
- `Smtp:*` (SMTP validation runs on startup; see notes below)

Recommended: configure secrets via .NET user-secrets (the API project already has a `UserSecretsId`).

```bash
dotnet user-secrets --project backend/VolunteerHub.API set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=VolunteerHubDB;Username=postgres;Password=<your-password>"
dotnet user-secrets --project backend/VolunteerHub.API set "Jwt:Key" "<your-long-random-jwt-signing-key>"
dotnet user-secrets --project backend/VolunteerHub.API set "Jwt:Issuer" "VolunteerHupAPI"
dotnet user-secrets --project backend/VolunteerHub.API set "Jwt:Audience" "VolunteerHupClients"
dotnet user-secrets --project backend/VolunteerHub.API set "Jwt:ExpiresInHours" "5"
```

SMTP settings (required by startup validation, even for local dev):
```bash
dotnet user-secrets --project backend/VolunteerHub.API set "Smtp:Host" "localhost"
dotnet user-secrets --project backend/VolunteerHub.API set "Smtp:Port" "1025"
dotnet user-secrets --project backend/VolunteerHub.API set "Smtp:FromAddress" "no-reply@volunteerhub.local"
dotnet user-secrets --project backend/VolunteerHub.API set "Smtp:FromName" "VolunteerHub"
dotnet user-secrets --project backend/VolunteerHub.API set "Smtp:UseSsl" "false"
# Username/Password: leave unset/empty for Mailpit local inbox; set both if your SMTP provider requires auth
```

To send real emails through Gmail, run `backend/setup-email.sh` in Git Bash instead. It asks for the address and an [App password](https://myaccount.google.com/apppasswords), sends a test email, and saves the settings in user-secrets.

The same settings can be given as environment variables. Names only; never commit the values:

| Variable | Purpose |
|---|---|
| `ConnectionStrings__DefaultConnection` | PostgreSQL connection string |
| `Jwt__Key` | Secret key that signs the tokens |
| `Jwt__Issuer`, `Jwt__Audience` | Issuer and audience of the tokens |
| `Jwt__ExpiresInHours` | Token lifetime in hours. Without it every token expires at once and nobody can log in |
| `Smtp__Host`, `Smtp__Port`, `Smtp__UseSsl` | Mail server |
| `Smtp__Username`, `Smtp__Password` | Mail account |
| `Smtp__FromAddress`, `Smtp__FromName` | Sender of the emails |
| `Frontend__BaseUrl` | Address of the site in email links (optional, default `http://localhost:4200`) |

### 3. Database migration and seeding

On startup, the API applies EF Core migrations automatically (`db.Database.Migrate()`) and then runs seed logic (`DbSeeder.Seed(...)`).

Manual migration command (optional / explicit):

```bash
cd backend
dotnet tool restore
dotnet ef database update --project VolunteerHub.Infra --startup-project VolunteerHub.API
```

## Run the backend

```bash
dotnet run --project backend/VolunteerHub.API --launch-profile https
```

The `https` profile is needed by the frontend, which sends its API requests to port 7169.

Default local URLs (from `launchSettings.json`):
- HTTP: `http://localhost:5216`
- HTTPS: `https://localhost:7169`

In Development, Swagger UI is enabled:
- `http://localhost:5216/swagger`
- `https://localhost:7169/swagger`

Hangfire dashboard (Admin-only):
- `/hangfire` (e.g. `http://localhost:5216/hangfire`)

> Note: The dashboard authorization checks the authenticated user role (Admin). If you open it directly in a browser without an authenticated admin context, access will be denied.

## Run the frontend

With the API running:

```bash
cd frontend
npm ci
npm start
```

Then open <http://localhost:4200>.

## API overview (actual controllers)

Base API route prefix is `/api/...` (controller-specific routes below).

### Auth (`/api/Auth`)
- `POST /api/Auth/register` - register volunteer (anonymous)
- `POST /api/Auth/verify-email` - confirm the email address with the 6-digit code (anonymous)
- `POST /api/Auth/resend-verification` - send a new code (anonymous)
- `POST /api/Auth/login` - login and receive JWT (anonymous)
- `POST /api/Auth/forgot-password` - email a password reset link (anonymous; same answer for every address)
- `POST /api/Auth/reset-password` - set a new password with the token from the link (anonymous)
- `POST /api/Auth/logout` - end the session

### Admin users (`/api/admin/users`) [Admin]
- `GET /api/admin/users` - list/search/filter users (pagination)
- `PUT /api/admin/users/{userId}/role` - assign role
- `PATCH /api/admin/users/{userId}/active-status` - activate/deactivate

### Skills (`/api/skills`)
- `GET /api/skills` - list skills (authenticated)
- `GET /api/skills/{id}` - get skill by id (authenticated)
- `POST /api/skills` - create skill (Admin)
- `PUT /api/skills/{id}` - update skill (Admin)
- `DELETE /api/skills/{id}` - delete skill (Admin)

### Events (`/api/Events`)
- `GET /api/Events` - list visible events (anonymous; visibility depends on role/auth)
- `GET /api/Events/{id}` - event details (anonymous; visibility enforced in service)
- `POST /api/Events` - create event (EventStaff)
- `PUT /api/Events/{id}` - update event (EventStaff + ownership)
- `POST /api/Events/{id}/publish` - publish event (EventStaff + ownership)
- `POST /api/Events/{id}/cancel` - cancel event (EventStaff + ownership)
- `DELETE /api/Events/{id}` - delete event (EventStaff + ownership)

### Shifts & signups (`/api`)
- `POST /api/events/{eventId}/shifts` - create shift (EventStaff + ownership)
- `PUT /api/shifts/{shiftId}` - update shift (EventStaff + ownership)
- `POST /api/shifts/{shiftId}/signup` - volunteer signs up (Volunteer)
- `GET /api/events/{eventId}/signups/pending` - pending signups for event (EventStaff + ownership)
- `POST /api/signups/{signupId}/approve` - approve signup (EventStaff + ownership)
- `POST /api/signups/{signupId}/reject` - reject signup (EventStaff + ownership; optional reason)
- `POST /api/signups/{signupId}/cancel` - cancel own signup (authenticated; service enforces owner + 24h rule)

### QR / attendance (`/api/ShiftQr`)
- `GET /api/ShiftQr/{id}/qr` - get shift QR PNG (EventStaff + ownership)
- `POST /api/ShiftQr/{id}/check-in?token=...` (or body token) - volunteer check-in (authenticated)
- `POST /api/ShiftQr/{id}/manual-check-in` - manual check-in (EventStaff)

### Volunteer profile & volunteers
- `GET /api/volunteers/me/profile` - my profile (authenticated)
- `PUT /api/volunteers/me/profile` - update my profile (authenticated)
- `PUT /api/volunteers/me/profile/skills` - replace my skills (Volunteer)
- `GET /api/volunteers/me/history` - my hours/history (Volunteer)
- `POST /api/FileUpolde/upload-image` - upload my profile photo (authenticated; multipart form field `file`)
- `GET /api/volunteers` - list volunteers (EventStaff; coordinator scoped)
- `GET /api/volunteers/{userId}` - volunteer details (EventStaff; coordinator scoped)

### Notifications (`/api/notifications`) [authenticated]
- `GET /api/notifications` - my notifications (paged)
- `GET /api/notifications/unread-count` - unread count
- `PATCH /api/notifications/{id}/read` - mark one as read
- `PATCH /api/notifications/read-all` - mark all as read

### Dashboard (`/api/dashboard`) [EventStaff]
- `GET /api/dashboard/kpis` - dashboard KPIs (active volunteers, upcoming events, hours this month, attendance rate)
- `GET /api/dashboard/charts/hours-per-month` - last 6 months hours chart data
- `GET /api/dashboard/charts/attendance-per-event` - top events attendance chart data

### Reports (`/api/reports`) [EventStaff]
- `GET /api/reports/volunteer-hours?from=YYYY-MM-DD&to=YYYY-MM-DD` - volunteer hours report rows for attended shifts in date range (`from` and `to` required)

### Admin jobs (`/api/admin/jobs`) [Admin]
- `POST /api/admin/jobs/mark-noshows` - manually trigger nightly no-show job
- `POST /api/admin/jobs/complete-events` - manually trigger nightly complete-events job

## Authentication and security

- **JWT Bearer** authentication is configured in `Program.cs`.
- JWT settings are bound from `Jwt` config (`Issuer`, `Audience`, `ExpiresInHours`, `Key`).
- Token claims include user id (`NameIdentifier`), name, email, and role.
- The frontend keeps the token in `sessionStorage`, so the session survives a refresh and ends when the tab is closed.
- A password reset does not cancel tokens that were already issued; they stay valid until they expire.
- `ICurrentUser` reads identity from JWT claims only (not request body).
- Role policies are defined in `AuthorizationPolicies` (`AdminOnly`, `VolunteerOnly`, `EventStaff`, `AuthenticatedUser`).
- Ownership checks for coordinator-owned event operations are enforced in services/guard (`EventOwnershipGuard`, service methods).
- Global exception middleware maps domain/validation errors to consistent JSON responses (`400/401/403/404/409`, plus `500` fallback).
- Swagger supports JWT via the `Authorize` button (Bearer token).
- Hangfire dashboard uses a custom Admin authorization filter.

Security/configuration notes:
- Do not commit real connection strings, JWT keys, or SMTP credentials.
- Use `appsettings.Example.json` as reference and provide real values via user-secrets or environment variables.
- SMTP startup validation fails fast if required SMTP settings are invalid/missing.

## Database and migrations

- ORM: EF Core (Code First) with Npgsql/PostgreSQL.
- DbContext: `VolunteerHub.Infra/Data/AppDbContext.cs`.
- Migrations: `backend/VolunteerHub.Infra/Migrations/` (includes initial schema and later updates such as QR/shift/signup/notification-related migrations).
- Startup behavior: `Program.cs` runs `db.Database.Migrate()` and then `DbSeeder.Seed(db, hasher)`.

Main entities (current model): `Role`, `User`, `VolunteerProfile`, `Skill`, `VolunteerSkill`, `Event`, `EventSkill`, `Shift`, `ShiftSignup`, `Notification`.

## Seeded demo logins (development)

The seeder creates demo users (if missing) and additional sample data (skills, volunteers, profiles, events, shifts, signups, notifications).

| Role | Email | Password |
|---|---|---|
| Admin | `admin@volunteerhub.com` | `Admin@123` |
| Coordinator | `Mohannad@volunteerhub.com` | `Mohannad@123` |
| Volunteer | `Faris@volunteerhub.com` | `Faris@123` |

Additional seeded volunteer accounts (same password pattern):
- `lina@volunteerhub.com` / `Volunteer@123`
- `omar@volunteerhub.com` / `Volunteer@123`
- `sara@volunteerhub.com` / `Volunteer@123`
- `yousef@volunteerhub.com` / `Volunteer@123`
- `hala@volunteerhub.com` / `Volunteer@123`
- `zaid@volunteerhub.com` / `Volunteer@123`
- `rana@volunteerhub.com` / `Volunteer@123`
- `tariq@volunteerhub.com` / `Volunteer@123`
- `dina@volunteerhub.com` / `Volunteer@123`

> These are development/demo credentials seeded by code for local/testing use. Change/remove them for any non-local/shared environment.

> The API sends no email to the demo accounts, so test Forgot password with a new account that uses a real address.

## Business workflows (implemented)

### Event lifecycle
- Events are created as `Draft` (service sets initial status).
- Draft/Published transitions are enforced by service logic (`Publish` requires at least one shift).
- Published/Draft can be cancelled via cancel operation (ownership enforced; cancel flow also handles related signups/notifications per service implementation).
- Public visibility rules are enforced in event query/service logic (anonymous users see published events; coordinators/admins have broader access per role/ownership).

### Shift signup lifecycle
Central state machine (`ShiftSignupStateMachine`) allows:
- `Pending -> Approved | Rejected | Cancelled`
- `Approved -> Cancelled | Attended | NoShow`

`Rejected`, `Cancelled`, `Attended`, and `NoShow` are terminal.

Additional implemented rules:
- Prevent duplicate signup for same shift (also enforced by unique index/migration).
- Capacity checks count **Approved** signups only.
- Signup approval checks overlap/conflicts and shift timing constraints in service logic.
- Volunteer cancellation is allowed only for the signup owner and only before the shift starts (24-hour rule enforced in service).
- QR/manual check-in credits hours and marks attendance; QR token is time-limited and rotated.

## Email / SMTP / Hangfire notes (current state)

- **M89-M91 implemented**: email contract, MailKit sender, typed SMTP settings, startup validation, example config.
- **M92 implemented**: Hangfire configured with PostgreSQL storage and server; `/hangfire` dashboard is Admin-protected.
- **Approval email enqueue path implemented**: `SignupEmailJob` exists and is enqueued on signup approval (`NotificationDispatcher.DispatchSignupApprovedAsync` uses Hangfire `IBackgroundJobClient`). FR-23 remains partial overall because not every notification scenario is email-integrated.
- **M95-M98 implemented (current codebase)**: delayed 24-hour shift reminder scheduling (`NotificationReminderScheduler` + `ShiftReminderJob`), nightly no-show job (`0 5 * * *` UTC), nightly complete-events job (`0 10 * * *` UTC), and Admin manual trigger endpoints (`/api/admin/jobs/*`).

Local SMTP test inbox (Mailpit example):
```bash
docker run --rm -p 1025:1025 -p 8025:8025 axllent/mailpit
```
Then configure SMTP to `Host=localhost`, `Port=1025`, `UseSsl=false`, empty username/password, and a valid `FromAddress`.

## Tests

Run all tests:

```bash
dotnet test backend/VolunteerHub.slnx
```

```bash
cd frontend
npm test -- --watch=false
```

The `VolunteerHub.Tests` project contains automated tests covering areas such as:
- authorization/policy/current-user behavior
- validation and exception handling
- event/shift/signup lifecycle and state-machine rules
- QR/check-in and no-show-related logic
- notifications (M87/M88) and email service/settings (M89-M91)
- Hangfire dashboard authorization filter

Some tests are integration-style and use EF Core/SQLite or HTTP pipeline setups depending on scenario. No PostgreSQL instance is required for the standard test project run unless a specific test is added/configured to require it.

## Known limitations / discrepancies (important)

- The password reset API has no automated backend tests yet. The two frontend pages have tests.
- FR-23 is still partial: approval-email Hangfire enqueue exists, but not every notification type/workflow is email-integrated and full end-to-end production email flow should still be validated.
- Reporting is partial: volunteer-hours JSON report endpoint exists, but export (CSV/PDF) and broader FR-27/FR-28 reporting deliverables are not present.
- README/team ownership details below are based on visible git history in this repository; if your team has an official ownership matrix, replace/extend it.

## Team / ownership (from git history)

Visible contributors in git history:
- **Mohannad Alshboul** (`Mohannad-Alshboul` / `alshboulmohannad@gmail.com`)
- **Abdallah Frehat** (`abdallah-Frehat` / `abdallahfrehat623@gmail.com`)
- **Lenda Azzam** (`lendaazzam725-source` / `lendaazzam725@gmail.com`)

Ownership (observed from commit/PR messages; approximate):
- **Mohannad Alshboul**: in-app notifications (M87-M88), email service/SMTP foundation (M89-M91), signup-track integration/fixes (M67-M76) and related merges.
- **Abdallah Frehat**: Hangfire setup/dashboard authorization (M92), notification/reminder contracts (M75), signup lifecycle pieces (M72/M73/M74) and related merges.
- **Lenda Azzam** (friend): Hangfire background jobs (M95-M98: shift reminder scheduling, nightly no-show, nightly complete-events, admin manual triggers) and dashboard/reporting backend (M99-M102/FR-25 dashboard KPIs/charts + volunteer-hours report endpoint) on `origin/develop`.

> The course brief asks for "team members and what each owned". If the instructor/team expects a formal per-member responsibility table beyond git history, update this section to the official team roster.

## Development notes

- Solution files:
  - `backend/VolunteerHub.slnx`
- Local EF tool is pinned in `backend/.config/dotnet-tools.json` (`dotnet-ef` `10.0.15`).
- Use `dotnet tool restore` before `dotnet ef` commands if the tool is not installed globally.

## License

No license file was found in this repository at the time of writing.
