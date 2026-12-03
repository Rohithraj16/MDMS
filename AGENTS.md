# AGENTS.md

## Project context

- Project: MDMS Phase 2 (Behaviour and Access).
- Stack: React frontend, ASP.NET Core C# Web API backend, PostgreSQL.
- Roles: EndUser, ZoneAdmin, Enterprise.

## Access and security

- A ZoneAdmin must only receive data for their own zone; enforce this on the server, not only in the UI.
- Never store plain-text passwords. Use BCrypt.
- Never commit secrets, including JWT secrets, SMTP passwords, database connection strings, or map keys. Use user-secrets or `.env`; commit only example files.
- Store and handle all dates in UTC for Npgsql.
- Emails must be unique and case-insensitive.
- Deactivated users cannot log in.

## UI rules

- Every form needs validation messages.
- Disable the submit button while saving.
- Show a success or error toast for form submissions.
- Keep code typed and follow the existing folder structure and naming conventions.

## Change scope

- Make small, focused changes.
- Do not rewrite code owned by other team members, especially data/CRUD, tables, charts, map, or notifications.
