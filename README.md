# MDMS Phase 2

Meter Data Management System with a React and TypeScript frontend, an ASP.NET Core Web API, and PostgreSQL.

## Run locally

Requirements: .NET 10 SDK, Node.js/npm, and PostgreSQL listening on `localhost:5432`.

### Configure the backend

Run these commands from the repository root in PowerShell. Use your own local database credentials and a strong demo password:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=mdms_db;Username=postgres;Password=YOUR_LOCAL_PASSWORD" --project backend\MDMS.API
dotnet user-secrets set "Authentication:DemoSeedPassword" "YOUR_LOCAL_DEMO_PASSWORD" --project backend\MDMS.API
dotnet user-secrets set "Authentication:Jwt:Secret" "YOUR_RANDOM_SECRET_OF_AT_LEAST_32_BYTES" --project backend\MDMS.API
dotnet user-secrets set "Authentication:Jwt:Issuer" "MDMS-local" --project backend\MDMS.API
dotnet user-secrets set "Authentication:Jwt:Audience" "MDMS-frontend" --project backend\MDMS.API
dotnet user-secrets set "Authentication:Jwt:ExpiryMinutes" "60" --project backend\MDMS.API
```

The API project already has a User Secrets ID. For environment-variable configuration, use the equivalent double-underscore names, such as `ConnectionStrings__DefaultConnection` and `Authentication__Jwt__Secret`.

Install the EF CLI tool if `dotnet ef` is not available:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.15
```

Apply the existing PostgreSQL migrations:

```powershell
dotnet ef database update --project backend\MDMS.Infrastructure --startup-project backend\MDMS.API
```

In Development, starting the API seeds sample zones and records when needed, then creates the authentication demo accounts. The database must be migrated first.

```powershell
dotnet run --project backend\MDMS.API --urls http://localhost:5247
```

### Configure and run the frontend

```powershell
Copy-Item .env.example .env.local
npm.cmd install
npm.cmd run dev
```

The frontend runs at `http://localhost:5173` and uses `VITE_API_URL` from `.env.local` (default: `http://localhost:5247`). Production type-check and build: `npm.cmd run build`.

## Demo accounts

The Development seeder uses the same password for all listed accounts: the local value configured as `Authentication:DemoSeedPassword`. Set it before the first API startup and use that value to sign in; no demo password is committed to this repository. Existing seeded accounts are not automatically assigned a new password if you later change the setting.

| Email | Role | Account state | Password |
| --- | --- | --- | --- |
| `enterprise.demo@mdms.example.test` | Enterprise | Active | Your configured `Authentication:DemoSeedPassword` |
| `zone.admin.one@mdms.example.test` | ZoneAdmin | Active | Your configured `Authentication:DemoSeedPassword` |
| `zone.admin.two@mdms.example.test` | ZoneAdmin | Active | Your configured `Authentication:DemoSeedPassword` |
| `end.user.one@mdms.example.test` | EndUser | Active | Your configured `Authentication:DemoSeedPassword` |
| `end.user.two@mdms.example.test` | EndUser | Active | Your configured `Authentication:DemoSeedPassword` |
| `end.user.three@mdms.example.test` | EndUser | Active | Your configured `Authentication:DemoSeedPassword` |
| `deactivated.user@mdms.example.test` | EndUser | Deactivated; login is denied | Same configured value; account cannot log in |

## Authentication and access

- Login issues a JWT; the frontend stores the session and sends it as a Bearer token.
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
dotnet user-secrets set "Email:Smtp:Sender" "MDMS Development <YOUR_SENDER_EMAIL>" --project backend\MDMS.API
dotnet user-secrets set "FrontendBaseUrl" "http://localhost:5173" --project backend\MDMS.API
```

To test the full reset flow:

1. Start PostgreSQL, apply migrations, and run the API and frontend.
2. Open `/forgot-password` and submit an active demo account email.
3. Open the Ethereal inbox and follow the reset link. It points to `/reset-password/{token}` and expires after 30 minutes.
4. Choose a new password, then sign in with it. The reset token is single-use; revisiting or reusing it is rejected.

## Security notes

- Passwords are stored only as BCrypt hashes; password input is never logged.
- Reset tokens are cryptographically random, stored only as hashes, expire after 30 minutes, and cannot be reused.
- Keep JWT secrets, SMTP credentials, database passwords, and other secrets in .NET User Secrets or environment files. Never commit real values; `.env.example` and `appsettings.Example.json` contain placeholders only.

## Saiganesh — data, rules, tables, CSV

_Reserved for Saiganesh. Content not added yet._

### Data

_To be completed._

### Rules

_To be completed._

### Tables

_To be completed._

### CSV

_To be completed._

## Manasa — charts, map, notifications, reports, CSV & bulk APIs

Implemented Phase 2 backend APIs, EF Core migration, xUnit tests, and frontend integrations across End-User, ZoneAdmin, and Enterprise views.

### Database Migration

Apply the new Phase 2 schema migration before starting the updated backend:

```powershell
dotnet ef database update --project backend/MDMS.Infrastructure --startup-project backend/MDMS.API
```

- Migration `20261206111147_AddManasaPhase2Fields`: adds nullable `Zone.Latitude` and `Zone.Longitude` (with coordinate backfill for seeded zones), and `User.EmailNotificationsEnabled` / `User.SmsNotificationsEnabled`.

### Server Queries, CSV Import/Export & Bulk Operations

- **Filtered Queries & Pagination:** Server-side search, filtering, allow-listed sorting with deterministic tie-breakers, and strict `ZoneAdmin` zone scoping across audit logs, users, meters, customers, and zones.
- **CSV Import (`AllOrNothing`):** `POST /api/customers/import/preview|confirm` and `POST /api/meters/import/preview|confirm` validate headers, row formats, duplicates, and zone ownership before transactional persistence.
- **Formula-Safe CSV Exports:** UTF-8 BOM CSV exports with spreadsheet formula-injection neutralization (`Content-Type: text/csv`) for meters, audit logs, and reports.
- **Bulk User Deactivation & Snapshot Stats:** `POST /api/users/bulk-deactivate` (with cross-zone guard, `DeactivatedAt`, per-record results, and audit logging) and Enterprise-only year-end snapshot metrics (`GET /api/users/status-summary?year=`).

### Charts

- `GET /api/dashboard/consumption` (`Day` = 24 hourly, `Week` = 7 daily, `Month` = 4–5 weekly, `Year` = 12 monthly zero-filled UTC buckets).
- Role-scoped dashboards (`EndUser`, `ZoneAdmin`, and `GET /api/dashboard/enterprise?range=`) wired into frontend dashboard and meter analytics pages.

### Map

- Backend API: `GET /api/dashboard/enterprise-map` returns Enterprise-scoped zone coordinates (`Latitude`, `Longitude`) and live zone metrics from PostgreSQL.
- Frontend interactive geographic tile rendering is currently **BLOCKED** offline because no map package (e.g., `leaflet`) is installed in `package.json` and npm network installs are restricted; Enterprise Dashboard renders the API-backed zone coordinate and metrics table honestly until a map dependency can be added.

### Notifications & Preferences

- Recipient-scoped notifications (`GET /api/notifications/latest`, `POST|PATCH /api/notifications/{id}/read`, `POST|PATCH /api/notifications/read-all`) powering the shared header notification bell and unread badge.
- Alert status transitions (`PATCH /api/alerts/{id}/status`) with `ZoneAdmin` zone enforcement and audit logging.
- Per-user persisted notification preferences (`GET|PUT /api/settings/notification-preferences`) and Zone/Enterprise settings (`PUT /api/settings/zone`, `PUT /api/settings/enterprise`).

### Reports & PDF Generation

- Reports endpoints under `/api/reports` (`/zone-consumption`, `/meter`, `/enterprise-comparison`) with `/export` (CSV) and `/export-pdf` (PDF 1.4 via `SimplePdfDocument`), plus `GET /api/audit-logs/export`, `GET /api/audit-logs/export-pdf`, and `GET /api/bills/{id}/pdf`.
