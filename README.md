# MDMS Phase 3

Meter Data Management System with a React and TypeScript frontend, an ASP.NET Core Web API, and PostgreSQL.

## Run locally

Requirements:

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js LTS and npm](https://nodejs.org/)
- [PostgreSQL](https://www.postgresql.org/download/), running locally and accepting connections on `localhost:5432`

### Configure the backend

Run commands from the repository root. First create the local database (using `psql` or the PostgreSQL `createdb` utility):

```powershell
psql -U postgres -c "CREATE DATABASE mdms_db;"
```

Then configure .NET User Secrets with your local PostgreSQL credentials, a demo password, and a private JWT signing key. Never commit real credentials:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=mdms_db;Username=postgres;Password=YOUR_LOCAL_PASSWORD" --project backend/MDMS.API/MDMS.API.csproj
dotnet user-secrets set "Seed:DefaultPassword" "YOUR_LOCAL_DEMO_PASSWORD" --project backend/MDMS.API/MDMS.API.csproj
$secretBytes = New-Object byte[] 48
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($secretBytes)
$jwtKey = [Convert]::ToBase64String($secretBytes)
$rng.Dispose()
dotnet user-secrets set "Authentication:Jwt:Key" $jwtKey --project backend/MDMS.API/MDMS.API.csproj
dotnet user-secrets set "Authentication:Jwt:Issuer" "MDMS-local" --project backend/MDMS.API/MDMS.API.csproj
dotnet user-secrets set "Authentication:Jwt:Audience" "MDMS-frontend" --project backend/MDMS.API/MDMS.API.csproj
dotnet user-secrets set "Authentication:Jwt:AccessTokenMinutes" "60" --project backend/MDMS.API/MDMS.API.csproj
```

The API project already has a User Secrets ID. For backend environment-variable configuration, use double underscores for nested keys, for example `ConnectionStrings__DefaultConnection`, `Seed__DefaultPassword`, and `Authentication__Jwt__Key`. Keep the signing key in User Secrets or an environment secret; the API refuses to start without a key of at least 32 characters and valid JWT settings.

Install the EF CLI tool if `dotnet ef` is not available:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.15
```

Apply the existing PostgreSQL migrations (either via `dotnet ef` or the API CLI):

```powershell
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
# Or using the API CLI (with -e ASPNETCORE_ENVIRONMENT=Development when using User Secrets):
dotnet run --project backend/MDMS.API/MDMS.API.csproj -e ASPNETCORE_ENVIRONMENT=Development -- migrate
```

To create the first real Enterprise Admin account (after configuring `ConnectionStrings:DefaultConnection`):

```powershell
dotnet run --project backend/MDMS.API/MDMS.API.csproj -e ASPNETCORE_ENVIRONMENT=Development -- seed-admin --email admin@yourcompany.com --password "YourStrongPassword1!" --name "System Administrator"
```

Development demo users are disabled by default. To seed local development demo data/accounts, set `SEED_DEV_USERS=true` and `Seed:DefaultPassword` in Development (restricted to `mdms_db` or `MDMS_Development`). Never enable `SEED_DEV_USERS` or `VITE_ENABLE_DEV_LOGIN` in production.

```powershell
dotnet run --project backend/MDMS.API/MDMS.API.csproj -e ASPNETCORE_ENVIRONMENT=Development --urls http://localhost:5000
```

The API is available at `http://localhost:5000`; Swagger UI is at `http://localhost:5000/swagger`.

### Configure and run the frontend

```powershell
Copy-Item .env.example .env.local
npm install
npm run dev
```

The frontend runs at `http://localhost:5173`. `.env.example` documents `VITE_API_URL` (default: `http://localhost:5000`); keep backend secrets in .NET User Secrets, not in frontend environment files. Run `npm run build` for a production type-check and build, and `npm run lint` for ESLint.

### Environment variables

The checked-in `.env.example` documents frontend and backend variables (never commit real `.env` files):

| Variable | Used by | Purpose |
| --- | --- | --- |
| `VITE_API_URL` | React/Vite | API base URL; defaults to `http://localhost:5000` |
| `VITE_ENABLE_DEV_LOGIN` | React/Vite | Enables dev-only quick-login links when `true` (default `false`) |
| `FRONTEND_URL` | API | Allowed CORS origin and base URL for password-reset links (e.g. `http://localhost:5173`) |
| `SEED_DEV_USERS` | API | Enables Development demo user seeding and `/api/dev-auth` when `true` (default `false`) |
| `ConnectionStrings__DefaultConnection` | API | PostgreSQL connection string |
| `Seed__DefaultPassword` | API | Password assigned when `SEED_DEV_USERS=true` |
| `Authentication__Jwt__Key` | API | JWT signing key; at least 32 characters |
| `Authentication__Jwt__Issuer` | API | JWT issuer |
| `Authentication__Jwt__Audience` | API | JWT audience |
| `Authentication__Jwt__AccessTokenMinutes` | API | Positive access-token lifetime in minutes |
| `Authentication__Jwt__RememberMeDays` | API | Extended session lifetime in days when "Remember me" is checked (default `7`) |
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_SECURE` | API | SMTP server host, port, and TLS toggle (`false` for Mailpit, `true` for 465/587) |
| `SMTP_USER`, `SMTP_PASS`, `MAIL_FROM` | API | SMTP authentication credentials and `From` header (e.g. `MDMS <no-reply@mdms.local>`) |

Use colon-separated equivalents with `dotnet user-secrets` (e.g. `Email:Smtp:Host`, or set `SMTP_HOST` directly as an environment variable).

## Repository structure

```text
backend/
  MDMS.Domain/          Entities, enums, and domain rules
  MDMS.Application/     Use-case contracts, DTOs, and application rules
  MDMS.Infrastructure/  EF Core persistence, PostgreSQL migrations, queries, and seeders
  MDMS.API/             ASP.NET Core host, controllers, middleware, and authentication
Tests/
  MDMS.Tests/           xUnit tests
src/
  app/                  Routing and application setup
  components/           Shared UI components
  context/              Frontend context providers
  features/             Auth, end-user, zone, and enterprise screens
  services/             HTTP clients and session services
  shared/               Shared components, hooks, session, and theme
```

## Backend architecture rules

Project references must point inward through the layers:

- **Domain** contains framework-independent entities, enums, and domain rules. It references no other MDMS project.
- **Application** contains use-case/query contracts, DTOs, and application rules. It may depend on Domain, but not on Infrastructure or API.
- **Infrastructure** implements Application contracts and owns EF Core, PostgreSQL, migrations, repositories, and seeders. It may depend on Application and Domain.
- **API** is the composition root and HTTP boundary: controllers, authentication, middleware, and dependency-injection setup. It may depend on Application and Infrastructure; persistence logic belongs in Infrastructure.

## Phase 1 scope

Operational zone and enterprise screens are read-only. Add, edit, and activate controls validate input and show feedback only; they do not persist operational changes. Authentication, profile, and password-recovery flows are separate supported account workflows.

## Demo accounts

The Development seeder uses the same password for all listed accounts: the local value configured as `Seed:DefaultPassword`. Set it before the first API startup and use that value to sign in; no demo password is committed to this repository. Existing seeded accounts are not automatically assigned a new password if you later change the setting.

| Email | Role | Account state | Password |
| --- | --- | --- | --- |
| `enterprise.demo@mdms.example.test` | EnterpriseAdmin | Active | Your configured `Seed:DefaultPassword` |
| `zone.admin.one@mdms.example.test` | ZoneAdmin (Mangalore) | Active | Your configured `Seed:DefaultPassword` |
| `zone.admin.two@mdms.example.test` | ZoneAdmin (Udupi) | Active | Your configured `Seed:DefaultPassword` |
| `end.user.one@mdms.example.test` | EndUser (Mangalore) | Active | Your configured `Seed:DefaultPassword` |
| `end.user.three@mdms.example.test` | EndUser (Mangalore) | Active | Your configured `Seed:DefaultPassword` |
| `end.user.two@mdms.example.test` | EndUser (Udupi) | Active | Your configured `Seed:DefaultPassword` |
| `deactivated.user@mdms.example.test` | EndUser (Udupi) | Deactivated; login is denied | Your configured `Seed:DefaultPassword`; account cannot log in |

## Authentication and access

- Login uses `POST /api/auth/login` with `{ email, password, role, rememberMe }` (`role`: `end_user`, `zone_admin`, or `enterprise_admin`). On success, the API sets an `HttpOnly`, `SameSite=Lax` session cookie (`mdms_auth`, `Secure` outside local HTTP Development/Testing) and a CSRF cookie (`XSRF-TOKEN`). Checking "Remember me" extends both JWT and cookie expiration (`Authentication:Jwt:RememberMeDays`).
- Wrong email, wrong password, and wrong role all return HTTP `401` with the generic message `"Invalid email, password or role"`. Repeated failures trigger ASP.NET Core Identity lockout and IP rate limiting (`429`).
- JWTs are not stored in `localStorage` or `sessionStorage`; `sessionStorage` stores only non-secret user metadata (`id`, `name`, `email`, `role`, `zoneId`, `expiresAt`) for tab state, revalidated via `GET /api/auth/me` using the `HttpOnly` cookie. Cookie-authenticated mutating requests require the `X-CSRF-TOKEN` header.
- API controllers protect role-specific areas with server-side authorization (`EndUser`, `ZoneAdmin`, and `EnterpriseAdmin`), and React routes enforce matching role guards via `ProtectedRoute` and `RoleRoute`.
- `ICurrentUser` reads the authenticated user ID, role, and zone from JWT claims (`JwtTokenAccountStatusValidator` also checks `IsActive` and `TokenVersion` on every request). Query code reuses `ApplyAccessScope`: EndUsers see their own records, ZoneAdmins are restricted to their zone, and Enterprise users can access all applicable records.
- `GET /api/profile` loads profile details; `PUT /api/profile` saves or submits approval requests. `POST /api/settings/change-password` verifies the current password before changing it.

## Email and password recovery with Mailpit & SMTP

The .NET API sends SMTP email through MailKit (`MailKitEmailSender`), configured via `SMTP_HOST`, `SMTP_PORT`, `SMTP_SECURE`, `SMTP_USER`, `SMTP_PASS`, `MAIL_FROM`, and `FRONTEND_URL`.

### Local testing with Docker + Mailpit

1. Start PostgreSQL and Mailpit:

   ```powershell
   docker compose up -d
   ```

2. Run migrations and create your first Enterprise Admin user (or enable `SEED_DEV_USERS=true` in Development):

   ```powershell
   dotnet run --project backend/MDMS.API/MDMS.API.csproj -e ASPNETCORE_ENVIRONMENT=Development -- migrate
   dotnet run --project backend/MDMS.API/MDMS.API.csproj -e ASPNETCORE_ENVIRONMENT=Development -- seed-admin --email admin@mdms.local --password "StrongPassword1!"
   ```

3. Configure Mailpit environment/user-secret values (`SMTP_HOST=localhost`, `SMTP_PORT=1025`, `SMTP_SECURE=false`, `MAIL_FROM=MDMS <no-reply@mdms.local>`, `FRONTEND_URL=http://localhost:5173`), then start the API (`http://localhost:5000`) and Vite (`http://localhost:5173`).
4. Open `http://localhost:5173/forgot-password`, submit an active user's email, and observe the generic confirmation message.
5. Open the Mailpit web inbox at `http://localhost:8025` and click the **Reset password** button (links to `http://localhost:5173/reset-password?token=<raw-token>`).
6. Enter and confirm a new password. The API validates the password policy, invalidates prior sessions (`TokenVersion` + `SecurityStamp`), marks the token used, and sends a confirmation email.

### Switching to a real SMTP provider

Change only the SMTP environment variables (no code changes required):

- **Gmail (App Password):** `SMTP_HOST=smtp.gmail.com`, `SMTP_PORT=587`, `SMTP_SECURE=true`, `SMTP_USER=<your-gmail>`, `SMTP_PASS=<16-char-app-password>`, `MAIL_FROM=MDMS <your-gmail>`
- **Resend:** `SMTP_HOST=smtp.resend.com`, `SMTP_PORT=465` (or `587`), `SMTP_SECURE=true`, `SMTP_USER=resend`, `SMTP_PASS=<RESEND_API_KEY>`, `MAIL_FROM=MDMS <verified-domain-sender>`
- **SendGrid:** `SMTP_HOST=smtp.sendgrid.net`, `SMTP_PORT=587`, `SMTP_SECURE=true`, `SMTP_USER=apikey`, `SMTP_PASS=<SENDGRID_API_KEY>`, `MAIL_FROM=MDMS <verified-sender>`
- **Amazon SES:** `SMTP_HOST=email-smtp.<region>.amazonaws.com`, `SMTP_PORT=587`, `SMTP_SECURE=true`, `SMTP_USER=<SES_SMTP_USER>`, `SMTP_PASS=<SES_SMTP_PASSWORD>`, `MAIL_FROM=MDMS <verified-sender>`

## Security notes

- Passwords are hashed with ASP.NET Core Identity and BCrypt (legacy weak/plaintext hashes are upgraded on login); passwords and raw reset tokens are never logged.
- Password reset tokens are generated with 32 cryptographic random bytes, stored only as SHA-256 hashes in `PasswordResetTokens`, expire after 30 minutes, are single-use, and invalidate previous unused tokens and active sessions on reset.
- Keep JWT secrets, SMTP credentials, database passwords, and other secrets in `.env` (git-ignored) or .NET User Secrets. Never commit real values; `.env.example` and `appsettings.Example.json` contain placeholders only.

## Manasa — charts, map, notifications, reports, CSV & bulk APIs

Implemented Phase 2 backend APIs, EF Core migrations, xUnit tests, and frontend integrations across End-User, ZoneAdmin, and Enterprise views.

### Server Queries, CSV Import/Export & Bulk Operations

- **Filtered Queries & Pagination:** Server-side search, filtering, allow-listed sorting with deterministic tie-breakers, and strict `ZoneAdmin` zone scoping across audit logs, users, meters, customers, and zones.
- **CSV Import (`AllOrNothing`):** `POST /api/customers/import/preview|confirm` and `POST /api/meters/import/preview|confirm` validate headers, row formats, duplicates, and zone ownership before transactional persistence.
- **Formula-Safe CSV Exports:** UTF-8 BOM CSV exports with spreadsheet formula-injection neutralization (`Content-Type: text/csv`) for meters, audit logs, and reports.
- **Bulk User Deactivation & Snapshot Stats:** `POST /api/users/bulk-deactivate` (with cross-zone guard, `DeactivatedAt`, per-record results, and audit logging) and Enterprise-only year-end snapshot metrics (`GET /api/users/status-summary?year=`).

### Charts & Interactive Map

- `GET /api/dashboard/consumption` (`Day` = 24 hourly, `Week` = 7 daily, `Month` = 4–5 weekly, `Year` = 12 monthly zero-filled UTC buckets) rendered alongside Chart.js visualizations.
- `GET /api/dashboard/enterprise-map` returns Enterprise-scoped zone coordinates (`Latitude`, `Longitude`) and live zone metrics from PostgreSQL rendered on an interactive Leaflet + OpenStreetMap map with popups and coordinate table.

### Notifications & Preferences

- Recipient-scoped notifications (`GET /api/notifications/latest`, `POST|PATCH /api/notifications/{id}/read`, `POST|PATCH /api/notifications/read-all`) powering the shared header notification bell and unread badge.
- Alert status transitions (`PATCH /api/alerts/{id}/status`) with `ZoneAdmin` zone enforcement and audit logging.
- Per-user persisted notification preferences (`GET|PUT /api/settings/notification-preferences`) and Zone/Enterprise settings (`PUT /api/settings/zone`, `PUT /api/settings/enterprise`).

### Reports & PDF Generation

- Reports endpoints under `/api/reports` (`/zone-comparison`, `/zone-trend`, `/zone-consumption`, `/meter`, `/enterprise-comparison`) with `/export` (CSV) and `/export-pdf` (PDF 1.4 via `SimplePdfDocument`), plus `GET /api/audit-logs/export`, `GET /api/audit-logs/export-pdf`, and `GET /api/bills/{id}/pdf`.

## Phase 3 billing, payments and live operations

- Official tariff lives in `backend/MDMS.Application/Bills/OfficialTariff.cs`: first 100 kWh at ₹3.50, next 100 at ₹4.80, remaining at ₹6.00, ₹50 monthly fixed charge and 5% tax. Due date is the 12th of the following month; late fee is ₹25.
- Enterprise bill generation API: `POST /api/bills/generate` with `{ "billingMonth": "2026-11-01" }`. It is idempotent per meter and month. Run the script with `MDMS_API_URL`, `MDMS_ENTERPRISE_EMAIL`, `MDMS_ENTERPRISE_PASSWORD`, and `BILLING_MONTH=YYYY-MM`, then `npm run bills:generate`. Daily costs are allocated by daily usage share, rounded to paise, with the remainder assigned to the last reading day.
- Development billing demo: the existing-data flow never invents missing history. For a separate demonstration meter, set `MDMS_DEMO_PREPARE=YES` and run `npm run demo:prepare-billing` against the local Development API. The script first requires the Development-only bootstrap endpoint, creates a new `PHASE3-DEMO-*` meter for the seeded customer, records its commissioning value and 256 live-timestamp units, then generates the current-month bill twice to verify idempotency. It does not backdate readings or modify existing meters. The bill engine accepts the first commissioning reading as a baseline only when a meter was installed during that billing month.
- Run the reading simulator with `MDMS_API_URL`, `MDMS_ENTERPRISE_EMAIL`, and `MDMS_ENTERPRISE_PASSWORD`, then `npm run readings:simulate`. It produces monotonic cumulative readings every 10–30 seconds and can be stopped with Ctrl+C.
- The API hosts monthly bill generation, overdue/due reminder processing, inactive-meter alert checks, and notification delivery. The mock payment gateway accepts UPI, card or net banking method selection; it does not collect or process real card details. Successful payment receipts are downloadable PDFs.
- Backend tests: set `MDMS_TEST_POSTGRES` to a PostgreSQL test connection string, then run `dotnet test Tests/MDMS.Tests/MDMS.Tests.csproj`. The dashboard query integration test runs inside a rolled-back transaction. Frontend tests: `npm test`; production type-check/build: `npm run build`; ESLint: `npm run lint`.
- Demo sequence: run PostgreSQL and the API on port 5000, start Vite on port 5173, run the reading simulator, generate the selected billing month as Enterprise, inspect alerts as ZoneAdmin, then sign in as the meter owner to review/pay the bill and download its receipt.

Known delivery limits: the payment gateway is a mock service, SMS delivery is simulated in the backend log, and email delivery requires SMTP configuration. This repository setup is for a local demo; deployment credentials are not included.

## Phase 4 enhancements & workflows

- **Theme & Global UX:** Persistent light/dark theme (`ThemeProvider` with pre-hydration `<script>` and OS preference fallback), role-specific sidebar/breadcrumbs, accessible modals/dialogs, and interactive profile menu.
- **Session Inactivity Timeout:** `SessionTimeoutMonitor` tracks active JWT/`DevSession` sessions against the server policy (`autoLogoutMinutes`), warns/navigates cleanly to `/session-expired`, and handles HTTP `401` expirations.
- **Profile Change Approval Workflow:** `EndUser` and `ZoneAdmin` profile edits create persistent `ProfileChangeRequest` rows (`GET/POST /api/profile/requests`, `GET /api/approvals`, `POST /api/approvals/{id}/approve`, `POST /api/approvals/{id}/reject` with mandatory rejection reason) reviewed by Enterprise Admins; approval atomically synchronizes both domain `Users` and Identity `AspNetUsers` (`Email`, `UserName`, `NormalizedEmail`, `NormalizedUserName`, `FullName`, `PhoneNumber`).
- **Support Tickets & Customer Onboarding:** Full support ticket lifecycle (`GET/POST /api/support-tickets`, `PATCH /api/support-tickets/{id}/status`, optional linked bill/payment references) and centralized customer provisioning (`POST /api/customers`) plus Zone Admin assignment/reassignment (`PUT /api/zones/{id}/admin`).
- **Billing Run History & Itemized Statements:** Persistent `BillGenerationRun` audit records (`GET /api/bills/generation-history`), enterprise billing overview (`GET /api/bills/overview`), role-scoped bill filtering (`GET /api/bills`, `GET /api/bills/{id}`, `GET /api/bills/{id}/pdf`), and deterministic Development-only gateway simulation modes (`Default`, `Success`, `Failure`) on `POST /api/payments/pay`.
- **Meter Deactivation Audit & History:** Mandatory deactivation reason stored on `Meters.DeactivatedReason` and `Meters.DeactivatedAt`, reactivation checks preventing retired or inactive-zone/owner reactivation, and per-meter status audit history (`GET /api/meters/{id}/history`).

