# SaasStarter

A SaaS starter platform built with **ASP.NET Core 8 Razor Pages**, **ASP.NET Core Identity**, **EF Core** and **Bootstrap 5.3**. It includes authentication, three roles (Admin / Manager / Member), teams with email invitations, in-app and email notifications, and an insert-only audit log.

## Quick start

Requirements: the .NET 8 runtime and a .NET 8+ SDK (`dotnet --list-sdks`).

```bash
cd SaasStarter
dotnet run
```

Open **https://localhost:7248** (HTTP on http://localhost:5090 redirects to HTTPS). If the browser warns about the certificate, run `dotnet dev-certs https --trust` once.

On first start the app applies the EF Core migrations, creates the roles and settings, and seeds the test accounts. In Development it uses SQLite (`SaasStarter/App_Data/saasstarter.db`), so nothing needs to be installed.

### Test accounts (Development only)

All accounts use the password **`Test@12345`**.

| Email | Role | Team |
|---|---|---|
| admin@saasstarter.com | Admin | none |
| manager@saasstarter.com | Manager | Sales Team (its manager) |
| member@saasstarter.com | Member | Sales Team |

Seeding is controlled by `Seed:TestAccounts`. It is `true` in `appsettings.Development.json` and `false` in `appsettings.json`, so production databases never get accounts with a known password.

### Running the tests

```bash
dotnet test        # from the solution folder
```

`SaasStarter.Tests` starts the real app in memory against a throwaway SQLite database and checks:

- **Permission matrix:** every page for Admin, Manager, Member and anonymous users (allowed, Access Denied, or redirected to login).
- **SameTeam:** managers can't view, invite into or remove from another team, even by editing IDs in the URL.
- **Forged POSTs:** members and managers posting directly to admin handlers are refused, and the data stays unchanged.
- **Access Denied auditing:** every denied request writes an audit entry.
- **Auth flows:**
  - lockout after 5 failures
  - deactivated users can't sign in
  - email confirmation required before first login
  - password rules enforced
  - invite → register → join team as Member
  - forgot/reset password
  - 2FA with a real TOTP code
- **Security details:** secure HttpOnly cookie, anti-forgery enforcement, insert-only audit log.

## Configuration

### Database

Choose the provider with `Database:Provider` (`Sqlite` or `SqlServer`):

| File | Provider |
|---|---|
| `appsettings.json` (Production default) | `SqlServer` with LocalDB |
| `appsettings.Development.json` | `Sqlite` |

```json
"Database": { "Provider": "SqlServer" },
"ConnectionStrings": {
  "SqlServer": "Server=(localdb)\\mssqllocaldb;Database=SaasStarter;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True",
  "Sqlite": "Data Source=App_Data/saasstarter.db"
}
```

To use SQL Server locally, keep the secret out of source control with user secrets:

```bash
cd SaasStarter
dotnet user-secrets set "Database:Provider" "SqlServer"
dotnet user-secrets set "ConnectionStrings:SqlServer" "Server=...;Database=SaasStarter;User Id=...;Password=...;TrustServerCertificate=True"
```

In production, use environment variables: `Database__Provider=SqlServer` and `ConnectionStrings__SqlServer=...`.

#### Migrations

Each provider has its own migrations, through a thin `DbContext` subclass:

- `Data/Migrations/Sqlite` (`SqliteDbContext`)
- `Data/Migrations/SqlServer` (`SqlServerDbContext`)

Application code only depends on `ApplicationDbContext`. After a model change, add a migration for **both** providers:

```bash
dotnet ef migrations add <Name> --context SqliteDbContext    --output-dir Data/Migrations/Sqlite
dotnet ef migrations add <Name> --context SqlServerDbContext --output-dir Data/Migrations/SqlServer
```

Migrations are applied automatically at startup. `dotnet ef database update --context <Context>` also works.

### Email

Choose the provider with `Email:Provider`:

| Provider | Behaviour |
|---|---|
| `Pickup` (Development default) | Writes each email as an `.html` file to `App_Data/emails` and logs the path. Open the file to click confirmation, reset or invite links. |
| `Smtp` | Sends through `Email:Smtp` (Host, Port, EnableSsl, Username, Password). |
| `SendGrid` | Sends through the SendGrid v3 API using `Email:SendGrid:ApiKey`. |

```bash
dotnet user-secrets set "Email:Provider" "Smtp"
dotnet user-secrets set "Email:Smtp:Host" "smtp.example.com"
dotnet user-secrets set "Email:Smtp:Username" "apikey"
dotnet user-secrets set "Email:Smtp:Password" "<secret>"
# or
dotnet user-secrets set "Email:Provider" "SendGrid"
dotnet user-secrets set "Email:SendGrid:ApiKey" "<secret>"
```

`Email:FromAddress` and `Email:FromName` set the sender. A failed send is logged and never breaks the user's flow.

## Features

### Authentication (`Areas/Identity`, restyled)

- Register (full name, email, password), log in, log out, remember me.
- Email confirmation before first login. Confirmation links last 3 days; reset links last **1 hour**.
- Forgot/reset password. The response is the same whether or not the account exists.
- Optional 2FA with an authenticator app: QR code, 10 recovery codes, "remember this device".
- Lockout: **5 failed attempts lock the account for 15 minutes.**
- Password rules: 8+ characters with upper, lower, digit and symbol. Admins can tighten them in System Settings; the minimum length never drops below 8.
- Idle timeout: **30 minutes** of inactivity (sliding). "Remember me" keeps a persistent 14-day cookie instead.
- Deactivated users (`IsActive = false`) can't sign in by any path. Their existing sessions end within 1 minute, because the security stamp is re-validated every minute.

### Roles and authorization (`Authorization/`)

- Every user has exactly one role. Self-registered users get the default role (Member unless changed in settings; Admin is never allowed). Invited users always get Member. Only Admins change roles.
- **Policies:**
  - `AdminOnly` protects the `/Admin` folder.
  - `ManagerOrAdmin` protects the `/Team` folder.
  - A fallback policy requires sign-in for every page not explicitly public.
- **`SameTeam` requirement:** resource-based handlers for `Team` and `ApplicationUser`.
  - Admins always pass.
  - Managers pass only for the team they manage and its members.
  - It is checked on every Team page and handler, including the team ID and the target user ID of each POST.
- Every forbidden request (folder policy or handler `Forbid()`) goes to the Access Denied page and writes an `AccessDenied` audit entry. This happens in the cookie `OnRedirectToAccessDenied` event.
- Role changes reach the affected user's session within a minute, with no forced logout.

### Pages

| Area | Pages |
|---|---|
| Public | Landing page (hero, features, Login/Register) |
| All roles | Role-based dashboard; Profile (name, photo upload, phone); change password; 2FA; login history; Notifications (bell with unread count, mark one or all read); My activity |
| Manager + Admin | Team members (Admins pick any team) with remove; Invite users (7-day token link, revoke); Team reports (members, invites sent and accepted, activity by type, recent activity) |
| Admin | Users (pagination, search, role and status filters, details: change role, change team, activate/deactivate, unlock, send password reset); Teams (create, rename, delete, assign manager); System settings (company name, logo URL, default role, password rules); Billing placeholder; Audit log (filters by user, action and date range) |

### Audit and notifications

- **`AuditService`** writes every entry through its own DbContext scope, so audit rows are independent of the caller's transaction. It records:
  - login, failed login, logout, lockout
  - registration, email confirmation
  - password change and reset
  - 2FA on/off
  - role change, activate/deactivate, unlock
  - team create/rename/delete/manager/member changes
  - invites sent, accepted and revoked
  - settings changes, access denied
- `ApplicationDbContext` throws if anything tries to update or delete an `AuditLog` row.
- **`NotificationService`** creates in-app notifications and emails them for:
  - team invites
  - role changes
  - password changes and resets
  - new sign-ins

## Security notes

- HTTPS redirection, plus HSTS (1 year) outside Development.
- Auth, anti-forgery and TempData cookies are `Secure`, the auth and anti-forgery cookies are also `HttpOnly`, and all use `SameSite=Lax`.
- Anti-forgery tokens are validated automatically on every Razor Pages POST.
- Every form has server-side validation (data annotations plus checks in each handler).
- Profile photos: only JPG, PNG or WebP up to 2 MB. The file signature is checked and files get random names under `wwwroot/uploads/avatars`.
- Logo URLs must be `https://` or site-relative.
- Security headers: `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Referrer-Policy`.
- No secrets in source control. Use user secrets or environment variables, as shown above.

## Project structure

```
SaasStarter.sln
SaasStarter/
  Program.cs                 Identity, cookies, policies, Razor Pages conventions, pipeline
  Data/                      ApplicationDbContext (+ Sqlite/SqlServer subclasses), DatabaseSetup, DbSeeder, Migrations/{Sqlite,SqlServer}
  Models/                    ApplicationUser, Team, Invitation, Notification, AuditLog, SystemSetting, Roles/Policies
  Services/                  EmailSender, AuditService, NotificationService, TeamService, SettingsService,
                             AccountEmails, LoginEvents, IdentityCustomizations (sign-in manager, password validator, token provider)
  Authorization/             Policy registration, SameTeam requirement + handlers
  Areas/Identity/Pages/      Restyled account pages (login, register, 2FA, reset, lockout, access denied...)
  Pages/Dashboard, Profile, Notifications, Activity, Team, Admin
  ViewComponents/            Notification bell
  wwwroot/                   site.css, Bootstrap 5.3.3, Bootstrap Icons 1.11.3 (all local, no CDN)
SaasStarter.Tests/           xUnit + WebApplicationFactory integration tests
```

## Notes and extensions

- `AuditLog` has an extra `Details` column beyond the specified fields. It stores a readable description, such as "Member → Manager".
- Inviting an email that already has an account doesn't move that account. The user is notified and an Admin can move them from **Users → Details → Team**.
- A manager runs exactly one team. Assigning them to another team, changing their role or deactivating them releases the previous team.
"# SaaS-starter-platform-with-authentication-and-role-based-access-control" 
