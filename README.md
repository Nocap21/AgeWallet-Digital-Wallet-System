# Age Wallet – Digital Wallet System

A full-stack INR digital wallet application built with **ASP.NET Core 10, Angular 22, and SQL Server**.

## Features
Application Use Cases -

Age Wallet provides a simple platform for managing digital money:

Users: Manage wallet balances, deposit and withdraw funds, and transfer money to other registered users.

Transaction Tracking: Review transaction history and monitor money movement.

Administrators: Manage users, control wallet access, and monitor platform transactions.

### User
- Secure registration and JWT authentication.
- Create and manage a digital wallet.
- Deposit and withdraw funds.
- Transfer money between users.
- View transaction history with filters and pagination.

### Admin
- Dashboard with wallet and transaction statistics.
- View users and wallet statuses.
- Freeze and unfreeze wallets.
- Monitor platform-wide transactions.

## Tech Stack

- **Frontend:** Angular 22, TypeScript, HTML, SCSS
- **Backend:** C#, ASP.NET Core 10 Web API, Entity Framework Core 10
- **Database:** SQL Server, T-SQL Stored Procedures
- **Security:** JWT Authentication, Role-Based Authorization
- **Testing:** xUnit, Vitest
- **Tools:** Swagger, Git, GitHub

## Key Implementation Highlights

- Idempotent deposit, withdrawal, and transfer operations.
- Transactional database operations and concurrency handling.
- Deadlock-safe wallet locking during transfers.
- Input validation and protection against negative balances.
- User-level data isolation and admin access controls.

## Project Structure

```text
AgeWallet/
├── src/AgeWallet.Api/       # ASP.NET Core Web API
├── tests/AgeWallet.Tests/   # Backend integration tests
├── client/                  # Angular frontend
├── docs/                    # Project documentation
└── AgeWallet.sln
```

## Getting Started

**Prerequisites:** .NET SDK 10.0.302, SQL Server or LocalDB, Node.js and npm.

### Backend

Configure the database connection and required secrets using .NET User Secrets:

- `ConnectionStrings:Default`
- `Jwt:Key` (minimum 32 UTF-8 bytes)
- `Admin:Email`
- `Admin:Password`

Run the API from the repository root:

```bash
dotnet run --project src/AgeWallet.Api --launch-profile https
```

Swagger: `https://localhost:7150/swagger`

### Frontend

```bash
cd client
npm install
npm start
```

Application: `http://localhost:4200`

### Run Tests

Backend:

```bash
dotnet test AgeWallet.sln
```

Frontend:

```bash
cd client
npm test -- --watch=false
```

### Production Build

```bash
cd client
npm run build
```

