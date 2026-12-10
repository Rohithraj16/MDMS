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

Apply the existing PostgreSQL migrations:

```powershell
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
```

In Development, starting the API runs pending migrations and idempotently ensures two demo zones, their administrators and customers, and sample meters. Existing Phase 1 data is retained. The hosted seeder only runs in Development and is restricted to the `mdms_db` or `MDMS_Development` databases.

```powershell
dotnet run --project backend/MDMS.API/MDMS.API.csproj --urls http://localhost:5000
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

The checked-in `.env.example` contains the frontend setting:

| Variable | Used by | Purpose |
| --- | --- | --- |
| `VITE_API_URL` | React/Vite | API base URL; defaults to `http://localhost:5000` |
| `ConnectionStrings__DefaultConnection` | API | PostgreSQL connection string |
| `Seed__DefaultPassword` | API | Password assigned to seeded demo accounts |
| `Authentication__Jwt__Key` | API | JWT signing key; at least 32 characters |
| `Authentication__Jwt__Issuer` | API | JWT issuer |
| `Authentication__Jwt__Audience` | API | JWT audience |
| `Authentication__Jwt__AccessTokenMinutes` | API | Positive access-token lifetime in minutes |

Use the colon-separated equivalents with `dotnet user-secrets`. Optional SMTP configuration uses `Email__Smtp__Host`, `Email__Smtp__Port`, `Email__Smtp__Username`, `Email__Smtp__Password`, and `Email__Smtp__Sender`.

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

- Login uses `POST /api/auth/login` with `{ email, password }`; the response contains a JWT, `expiresAt`, and a user with `id`, `name`, `email`, `role`, and nullable `zoneId`. The React auth context keeps the active user and token in memory and stores the session in browser `sessionStorage` so a refresh in the same tab can revalidate through `GET /api/auth/me`.
- JWTs are not stored in `localStorage`. `sessionStorage` is cleared when the tab's session ends and on logout, expiry, or an authentication 401; legacy auth-session entries in `localStorage` are removed and require a fresh sign-in. The development role-switcher session is also tab-scoped.
- `sessionStorage` reduces persistence compared with `localStorage`, but it is still readable by JavaScript running on this origin and therefore does not protect tokens from XSS. The API currently issues bearer JWTs rather than an HttpOnly cookie; use a `Secure`, `HttpOnly`, `SameSite` cookie flow if the backend later supports it. The frontend never stores passwords; “Remember me” stores only the email address.
- API controllers protect role-specific areas with server-side authorization. `EndUser`, `ZoneAdmin`, and `Enterprise` access is checked on the server, not just hidden in navigation.
- `ICurrentUser` reads the authenticated user ID, role, and zone from JWT claims. Query code reuses `ApplyAccessScope`: EndUsers see their own records, ZoneAdmins are restricted to their zone, and Enterprise users can access all applicable records.
- `GET /api/profile` loads profile details; `PUT /api/profile` saves them. `POST /api/profile/change-password` verifies the current password before changing it.

## Email and password recovery (Approach B)

The .NET API sends SMTP email through MailKit. For development, create a test account at [Ethereal Email](https://ethereal.email/create). Ethereal captures messages for preview and does not deliver them to real recipients. Store its SMTP settings and the frontend URL in User Secrets:

```powershell
dotnet user-secrets set "Email:Smtp:Host" "smtp.ethereal.email" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:Port" "587" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:Username" "YOUR_ETHEREAL_USERNAME" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:Password" "YOUR_ETHEREAL_PASSWORD" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:SenderEmail" "YOUR_SENDER_EMAIL" --project backend\MDMS.API
dotnet user-secrets set "FrontendBaseUrl" "http://localhost:5173" --project backend\MDMS.API
```

To test the full reset flow:

1. Start PostgreSQL, apply migrations, and run the API and frontend.
2. Open `/forgot-password` and submit an active demo account email.
3. Open the Ethereal inbox and follow the reset link. It points to `/reset-password?email=...&token=...` and expires after 30 minutes.
4. Choose a new password, then sign in with it. The reset token is single-use; revisiting or reusing it is rejected.

## Security notes

- Passwords are stored using ASP.NET Core Identity's password hasher; password input is never logged.
- Reset and setup tokens are ASP.NET Core Identity data-protection tokens, expire after 30 minutes, and cannot be reused.
- Keep JWT secrets, SMTP credentials, database passwords, and other secrets in .NET User Secrets or environment files. Never commit real values; `.env.example` and `appsettings.Example.json` contain placeholders only.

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

