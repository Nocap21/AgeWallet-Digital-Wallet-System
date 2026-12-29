# Age Wallet — Digital Wallet System

Age Wallet is a full-stack INR digital wallet system built with ASP.NET Core 10 Web API, SQL Server (Entity Framework Core + T-SQL stored procedures), and an Angular 22 standalone SPA.

## 1. Project Overview

The system provides role-based digital wallet accounts (`User` and `Admin`) with strict monetary precision (`decimal(18,2)`), idempotent money-moving operations, deadlock-safe row locking for transfers, and UTC-standardized timestamps rendered in local time on the client.

## 2. Features & Capabilities

### User Capabilities
- **Authentication:** Register (`POST /api/auth/register`) and log in (`POST /api/auth/login`) using email and password. Public registration always creates a `User` account.
- **Wallet Management:** Create a single INR wallet starting at `0.00` (`POST /api/wallet`) and view balance and status (`GET /api/wallet`).
- **Deposit & Withdrawal:** Simulated INR deposits (`POST /api/wallet/deposit`) and withdrawals (`POST /api/wallet/withdraw`) requiring an `Idempotency-Key` header.
- **Transfers:** Send INR to another user's wallet by recipient email (`POST /api/transfers`) with two-step confirmation in the UI, `Idempotency-Key` protection, and balance privacy (recipient balance is never returned).
- **Transaction History:** Paginated history (`GET /api/wallet/transactions`) with filters for transaction type (`Deposit`, `Withdrawal`, `Transfer`) and local date range (converted to UTC).
- **Validation & Safety:** Amounts must be `> 0`, `<= 1,000,000.00`, and have at most `2` decimal places. Frozen wallets cannot deposit, withdraw, send, or receive, though they can still view balance and history.

### Admin Capabilities
- **Admin Console:** Overview dashboard displaying total users, active wallets, frozen wallets, users without a wallet, and total transactions.
- **User & Wallet Management:** View all users and wallet statuses (`GET /api/admin/users`) and freeze or unfreeze wallets (`POST /api/admin/wallets/{id}/freeze`, `POST /api/admin/wallets/{id}/unfreeze`). Admins have no wallet and cannot modify balances.
- **Global Transaction Monitoring:** View all platform transactions (`GET /api/admin/transactions`) with type, date-range, and pagination filters.

## 3. Technology Stack

- **Backend:** .NET 10 (`net10.0`), ASP.NET Core Web API, `Microsoft.AspNetCore.Authentication.JwtBearer` (`10.0.0`), `Swashbuckle.AspNetCore` (`7.2.0`), `PasswordHasher<User>`
- **Database:** SQL Server / SQL Server LocalDB, Entity Framework Core (`Microsoft.EntityFrameworkCore.SqlServer` `10.0.0`), T-SQL stored procedures (`usp_Deposit`, `usp_Withdraw`, `usp_Transfer`)
- **Frontend:** Angular `^22.3.0`, TypeScript `~6.0.2`, RxJS `~7.8.0`, `@angular/build` `^22.3.2`
- **Testing:** xUnit `2.9.3` & `Microsoft.AspNetCore.Mvc.Testing` `10.0.0` (backend integration tests); Vitest `^5.0.0` & `jsdom` `^31.0.0` (frontend unit tests)

## 4. Repository Structure

```text
AgeWallet.sln
global.json                      # Pins .NET SDK 10.0.302 (rollForward: latestFeature)
docs/
  AGENTS.md                      # Agent/development rules
  design.md                      # Phase 0 & Phase 3 architecture and API specification
src/
  AgeWallet.Api/                 # ASP.NET Core Web API
    Controllers/                 # AuthController, WalletController, TransfersController, AdminController
    Data/                        # AppDbContext, AdminSeeder, DesignTimeDbContextFactory
    DTOs/                        # Request/response contracts and validation
    Entities/                    # User, Wallet, Transaction
    Migrations/                  # EF Core schema + stored procedure migrations
    Services/                    # AuthService, JwtTokenService, WalletService, AdminService
    Program.cs                   # DI, JWT auth, middleware, startup migration/seeding
    appsettings.json             # Base non-secret configuration
tests/
  AgeWallet.Tests/               # xUnit integration tests against isolated LocalDB *_Test DBs
client/                          # Angular 22 standalone SPA
  proxy.conf.json                # Dev proxy forwarding /api -> https://localhost:7150
  src/app/
    core/                        # Guards, auth interceptor, models, services, utils, validators
    features/                    # Auth, Wallet, Transactions, and Admin components
```

## 5. Prerequisites & Required Tool Versions

- **.NET SDK:** `10.0.302` (or compatible `10.0.x` feature band per `global.json`)
- **SQL Server:** SQL Server LocalDB (`(localdb)\mssqllocaldb`) for local development and xUnit integration tests, or a SQL Server instance
- **Node.js & npm:** Node.js compatible with Angular 22 and npm (`client/package.json` specifies `npm@10.9.8`)
- **EF Core CLI (optional, for manual migrations):** `dotnet-ef`

## 6. Backend Setup & Execution

1. Configure local secrets (see [Section 9](#9-required-configuration--secrets)).
2. Run the API from the repository root:

```bash
dotnet run --project src/AgeWallet.Api --launch-profile https
```

- HTTPS endpoint: `https://localhost:7150` (HTTP: `http://localhost:5150`)
- Swagger UI (Development only): `https://localhost:7150/swagger`
- In `Development`, `Program.cs` automatically runs `db.Database.MigrateAsync()` and `AdminSeeder.SeedAsync()` on startup.

## 7. Frontend Installation & Execution

1. Install dependencies (if not already installed):

```bash
cd client
npm install
```

2. Start the Angular development server (proxies `/api` to `https://localhost:7150` via `client/proxy.conf.json`):

```bash
npm start
```

The application is served at `http://localhost:4200`.

## 8. SQL Server Database Setup & Migrations

All schema definitions, constraints, indexes, and stored procedures live in `src/AgeWallet.Api/Migrations/`:
- `20261228134917_InitialCreate` — `Users`, `Wallets` (`CK_Wallets_Balance_NonNegative`), and `Transactions` (`IX_Transactions_RequestedByUserId_IdempotencyKey`) tables.
- `20261228185719_AddWalletStoredProcedures` — `dbo.usp_Deposit` and `dbo.usp_Withdraw`.
- `20261228192000_AddTransferStoredProcedure` — `dbo.usp_Transfer` (locks lower wallet `Id` first to prevent deadlocks).

**Local Development:** Running the API in `Development` automatically applies pending migrations on startup.

**Manual Migration (when needed):**
```bash
dotnet ef database update --project src/AgeWallet.Api
```

## 9. Required Configuration & Secrets

`appsettings.json` intentionally omits secrets. For local development, use .NET User Secrets (`UserSecretsId`: `7f8e4a2b-9c3d-4e5f-8a1b-2c3d4e5f6a7b` in `src/AgeWallet.Api/AgeWallet.Api.csproj`):

```bash
dotnet user-secrets --project src/AgeWallet.Api set "ConnectionStrings:Default" "Server=(localdb)\\mssqllocaldb;Database=AgeWallet;Trusted_Connection=True;MultipleActiveResultSets=true"
dotnet user-secrets --project src/AgeWallet.Api set "Jwt:Key" "<your-32-plus-byte-secret-key>"
dotnet user-secrets --project src/AgeWallet.Api set "Admin:Email" "<admin-email>"
dotnet user-secrets --project src/AgeWallet.Api set "Admin:Password" "<admin-password>"
```

| Key | Requirement |
|---|---|
| `ConnectionStrings:Default` | SQL Server connection string used by `AppDbContext`. |
| `Jwt:Key` | Signing key of **at least 32 UTF-8 bytes** (startup throws if missing or shorter). |
| `Admin:Email` | Email for the seeded `Admin` user (`AdminSeeder` skips seeding if missing). |
| `Admin:Password` | Password for the seeded `Admin` user (`AdminSeeder` skips seeding if missing). |

Optional JWT settings in `appsettings.json`: `Jwt:Issuer` (default `AgeWallet.Api`), `Jwt:Audience` (default `AgeWallet.Client`), and `Jwt:ExpiryMinutes` (default `60`).

## 10. Backend & Frontend Testing Commands

### Backend Integration Tests (xUnit + LocalDB)
`WalletWebApplicationFactory` creates an isolated `AgeWallet_<guid>_Test` LocalDB database per test fixture and deletes it on teardown.

```bash
dotnet test AgeWallet.sln
```

### Frontend Unit Tests (Vitest)
```bash
cd client
npm test -- --watch=false
```

## 11. Angular Production Build

Build the optimized static bundle from `client/`:

```bash
cd client
npm run build
```

Output is generated in `client/dist/` (configured with production budgets in `client/angular.json`).

## 12. Backend Publishing Guidance

Publish the ASP.NET Core API in `Release` configuration:

```bash
dotnet publish src/AgeWallet.Api/AgeWallet.Api.csproj -c Release -o ./publish
```

Before running the published binary in a non-Development environment, supply `ConnectionStrings:Default`, `Jwt:Key`, `Admin:Email`, and `Admin:Password` via environment variables or your environment's configuration provider.

## 13. Current Deployment Considerations & Limitations

The core application is implemented, but production deployment hardening is **not yet implemented**:
- **No automatic production migrations:** `Program.cs` only calls `db.Database.MigrateAsync()` in `Development` and `Testing`. Production databases must be migrated manually before starting the API.
- **No health check endpoints:** No `/health` or readiness endpoints are currently mapped.
- **No CORS policy:** Cross-origin requests are not configured in `Program.cs`; local development relies on `client/proxy.conf.json`, and production would require either same-origin hosting or explicit CORS configuration.
- **No rate limiting or HSTS customization:** Only default `UseHttpsRedirection()` (outside `Testing`) is present.
- **No containerization or CI/CD workflows:** No `Dockerfile` or pipeline files exist in the repository.

## 14. Basic Manual Smoke-Test Checklist

1. Start the backend (`dotnet run --project src/AgeWallet.Api --launch-profile https`) and frontend (`cd client && npm start`).
2. Open `http://localhost:4200`, register a new user, and verify redirect to `/wallet`.
3. Click **Create wallet** and confirm the balance displays `₹0.00` with status `Active`.
4. Deposit an amount (e.g., `500.00`), withdraw a smaller amount (e.g., `100.00`), and verify the balance updates to `₹400.00`.
5. Register a second user in another browser/incognito session, create their wallet, and transfer `50.00` from the first user using the two-step confirmation.
6. Open **Transaction History**, filter by type/date, and verify timestamps, directions, and balances.
7. Log in with the seeded `Admin` credentials, verify `/admin` stats, freeze a user's wallet on `/admin/users`, confirm the user receives a `422` error when attempting a deposit/withdrawal/transfer, then unfreeze the wallet and confirm operations succeed again.
