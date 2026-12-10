# MDMS API

The API targets ASP.NET Core 10 and uses Entity Framework Core with the Npgsql PostgreSQL provider.

## Local setup

Run commands from the repository root. Start a PostgreSQL server on `localhost:5432`, then store the connection string with .NET User Secrets:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=mdms_db;Username=postgres;Password=YOUR_LOCAL_PASSWORD" --project backend\MDMS.API
dotnet user-secrets set "Seed:DefaultPassword" "YOUR_LOCAL_DEMO_PASSWORD" --project backend\MDMS.API
```

The Development seeder uses `Seed:DefaultPassword` for its demo accounts; it must meet the configured Identity policy (at least 8 characters with uppercase, lowercase, digit, and symbol). Identity passwords are created through `UserManager`; legacy Phase 1 records remain intact. Alternatively, set `ConnectionStrings__DefaultConnection` and `Seed__DefaultPassword` as environment variables. Do not put credentials in tracked settings files. `appsettings.Example.json` contains placeholders only.

Configure JWT settings locally in User Secrets before starting the API:

```powershell
$bytes = New-Object byte[] 48
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$jwtKey = [Convert]::ToBase64String($bytes)
$rng.Dispose()
dotnet user-secrets set "Authentication:Jwt:Key" $jwtKey --project backend\MDMS.API
dotnet user-secrets set "Authentication:Jwt:Issuer" "MDMS-local" --project backend\MDMS.API
dotnet user-secrets set "Authentication:Jwt:Audience" "MDMS-frontend" --project backend\MDMS.API
dotnet user-secrets set "Authentication:Jwt:AccessTokenMinutes" "60" --project backend\MDMS.API
```

For production, provide these settings through the deployment platform's environment or secret manager:

- `ConnectionStrings__DefaultConnection`: PostgreSQL connection string.
- `Authentication__Jwt__Key`: private signing key with at least 32 characters.
- `Authentication__Jwt__Issuer`: expected token issuer.
- `Authentication__Jwt__Audience`: expected token audience.
- `Authentication__Jwt__AccessTokenMinutes`: positive access-token lifetime in minutes.
- `ASPNETCORE_ENVIRONMENT`: set to `Production`.

The API fails during startup if any JWT setting is missing or invalid. User Secrets are intended for local development and are not a production configuration source. Never commit the signing key or place it in tracked settings files. The development bootstrap endpoint is only discovered in the Development environment.

The API exposes `POST /api/auth/login` and bearer-protected `GET /api/auth/me`. Login uses ASP.NET Core Identity, returns a generic `Invalid email or password` response for unknown emails, incorrect passwords, and locked accounts, and returns `403` for a deactivated account after valid credentials are supplied.

ASP.NET Core Identity stores its accounts and roles in the `AspNet*` tables. The existing Phase 1 `Users` table and records are retained; production records are not automatically converted. In Development, the seeder ensures two zones, one EnterpriseAdmin, one ZoneAdmin per zone, two EndUsers per zone (including a deactivated test account), and meters for each customer. It uses `Seed:DefaultPassword` to create Identity accounts through `UserManager`; existing Phase 1 data is never deleted. The Identity migration adds the three standard roles and the nullable `ApplicationUser.ZoneId` relationship to `Zones`.

## Development email

Create a free test mailbox at [Ethereal Email](https://ethereal.email/create), then save its SMTP credentials locally:

```powershell
dotnet user-secrets set "Email:Smtp:Host" "smtp.ethereal.email" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:Port" "587" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:Username" "YOUR_ETHEREAL_USERNAME" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:Password" "YOUR_ETHEREAL_PASSWORD" --project backend\MDMS.API
dotnet user-secrets set "Email:Smtp:SenderEmail" "YOUR_SENDER_EMAIL" --project backend\MDMS.API
dotnet user-secrets set "FrontendBaseUrl" "http://localhost:5173" --project backend\MDMS.API
```

Ethereal captures test messages for preview instead of delivering them to real recipients. The API uses `IEmailSender` for email delivery. In Development, if SMTP is not configured, email is skipped and logged without including reset or setup tokens. SMTP credentials belong in user-secrets or environment variables, never in source.

Password recovery is available through `POST /api/auth/forgot-password` and `POST /api/auth/reset-password` (email, token, and newPassword). New Identity accounts can receive a setup link through `IPasswordWorkflowService.SendAccountSetupLinkAsync` when provisioned, then complete setup through `POST /api/auth/setup-account`. Reset and setup tokens are single-use and expire after 30 minutes. Profile details require a bearer token at `PUT /api/profile`; authenticated password changes are available at `POST /api/settings/change-password` and the existing profile alias.

Apply the migrations (this creates the database if it does not exist):

```powershell
dotnet ef database update --project backend\MDMS.Infrastructure --startup-project backend\MDMS.API
```

To add a migration before applying it:

```powershell
dotnet ef migrations add <MigrationName> --project backend\MDMS.Infrastructure --startup-project backend\MDMS.API --output-dir Migrations
```

Run the API on the frontend's default development URL:

```powershell
dotnet run --project backend\MDMS.API --urls http://localhost:5247
```

In Development, the API applies migrations and idempotently seeds sample data on startup. The hosted seeder is restricted to databases named `mdms_db` or `MDMS_Development` to avoid changing other databases. Date/time values stored as PostgreSQL `timestamp with time zone` must use UTC; the current entities use `DateTimeOffset`, and the seeder constructs UTC values.

## Endpoints

- Zone management endpoints below are restricted to `EnterpriseAdmin`. Zone status changes use a two-step confirmation: send `status: 1` (Inactive) with `confirmDeactivation: false` and the current `version` to receive the active-meter count, then repeat with `confirmDeactivation: true`, the returned version, and that count as `expectedAffectedMeters`. The server rechecks both before deactivating the zone and active meters. Zones and meters are soft-deactivated. A stale version returns `409 Conflict`.
- `GET /api/zones` (paged) and `GET /api/zones/{id}`
- `POST /api/zones`, `PUT /api/zones/{id}`, and `PATCH /api/zones/{id}/status`
- Zone create/update requires `name`, `location`, `pincode`, `latitude`, and `longitude`. Coordinates are decimal degrees; `latitude` must be between -90 and 90 and `longitude` between -180 and 180. Supplying an optional `admin` object creates a passwordless Identity `ZoneAdmin`, assigns the role, and sends an account setup link.
- Existing zones retain null coordinates until an administrator supplies them through the update endpoint; the API requires coordinates for every create and update.
- `GET /api/customers` (optional `zoneId` query parameter)
- `GET /api/customers/{customerId}` (customer and associated meter details)
- `GET /api/meters` (optional `zoneId` and `status` query parameters)
- `GET /api/meters/{meterNumber}` (meter and registered customer details)
- `GET /api/dashboard/end-user?userId={userId}&range=day|week|month|year`
- `GET /api/zones/{zoneId}/dashboard?period=weekly|monthly`
- `POST /api/meters` to add an active meter for an existing customer:

  ```json
  {
    "meterNumber": "MTR-2001",
    "customerId": 1
  }
  ```

The dashboard response includes active meter count, average daily usage per meter, pending alert count, and period consumption. The Zone Dashboard can also export the selected data as a CSV report.
