# Homemade Bakery – Backend API

ASP.NET Core 8 Web API (Clean Architecture) for a small home-bakery online shop: biscuits and cakes, per-product customisation,
cart, addresses, cash-on-delivery orders, automated two-way e-mail notifications (admin ↔ customers) through a durable database-backed queue, and an admin dashboard.

* Endpoint reference: [docs/API.md](docs/API.md) · OpenAPI contract: [docs/openapi.v1.json](docs/openapi.v1.json) · Swagger UI: `/swagger` (Development)

## Solution layout

```
Bakery.slnx
src/
  Bakery.Domain          Entities + business rules (Product, Order status flow, Cart merge, order audit history, change requests, email queue backoff, address snapshot)
  Bakery.Application     DTOs, FluentValidation validators, service interfaces + implementations, repository abstractions
  Bakery.Infrastructure  EF Core (SQL Server), migrations, repositories, Identity, JWT, SMTP (MailKit `EmailService`), background email worker, image storage
  Bakery.API             Controllers, JWT auth, exception middleware, Swagger, rate limiting, Serilog, static image hosting
tests/
  Bakery.Tests           xUnit unit tests + HTTP integration tests (WebApplicationFactory, SQLite in-memory, fake SMTP)
docs/                    API.md, openapi.v1.json
```

Dependencies point inwards: API → Application/Infrastructure → Application → Domain.

## Prerequisites

* .NET SDK 8 or newer (the projects target `net8.0`)
* SQL Server – the default connection string uses **LocalDB** (`(localdb)\MSSQLLocalDB`)
* An SMTP account only if you want real emails (orders work without it; emails stay queued and retry)

## Local setup

```powershell
cd API
dotnet restore Bakery.slnx

# Secrets live outside source control
cd src\Bakery.API
# Set these only for the first database initialization; ApplicationSettings.AdminEmail is authoritative afterward.
dotnet user-secrets set "AdminSeed:Email"        "owner@yourbakery.com"
dotnet user-secrets set "AdminSeed:Password"     "admin"
dotnet user-secrets set "AdminSeed:MobileNumber" "9876543210"      # optional
# optional – real SMTP
dotnet user-secrets set "Email:Host" "smtp.example.com"
dotnet user-secrets set "Email:Port" "587"
dotnet user-secrets set "Email:Username" "smtp-user"
dotnet user-secrets set "Email:Password" "<smtp password>"
dotnet user-secrets set "Email:FromAddress" "orders@yourbakery.com"

dotnet run --launch-profile http      # http://localhost:5143/swagger
```

In `Development` the app applies EF migrations on start (`Database:Initialization = Migrate`), seeds the `Admin` / `Customer` roles,
the five product categories (via migration) and the initial Admin account (only if `AdminSeed:Email` and `AdminSeed:Password` are
set; an existing account is never overwritten). A development-only JWT key is in `appsettings.Development.json`.

**First admin login:** sign in with the email configured during initial database setup and the initial password, then call `POST /api/auth/change-password`
(`currentPassword`, `newPassword`, `confirmPassword`). Until that is done every admin API returns **403**. The new password must satisfy the
password policy (≥ 8 chars, upper, lower, digit, special); the response contains a fresh token to use from then on. Paste the token into
Swagger's **Authorize** button, then set prices and stock on the five starter products (Butter Biscuits, Half Moon Biscuits, Cupcakes,
Oats Biscuits, Chocolate Biscuits). They are created once on an empty catalogue as **unavailable, price 0, stock 0**, so nothing is sold until
the admin configures real values. Their names come from `Catalog:InitialProducts` in configuration, not from code.

### Database migrations

```powershell
# create a new migration after changing entities
dotnet ef migrations add <Name> -p src\Bakery.Infrastructure -s src\Bakery.API -o Persistence\Migrations
# apply to a database
dotnet ef database update -p src\Bakery.Infrastructure -s src\Bakery.API --connection "<connection string>"
# idempotent SQL script for DBAs
dotnet ef migrations script --idempotent -p src\Bakery.Infrastructure -s src\Bakery.API -o bakery.sql
```

The initial migration (`20261226124823_InitialCreate`) creates the Identity tables plus categories (seeded), products, ingredients, images,
customisation groups/options, carts, addresses (filtered unique index = one default per customer), orders, order items, outbox and
revoked tokens, with `decimal(18,2)` money columns and non-negative price/stock check constraints.
`20261227025100_EmailNotificationsAndOrderRequests` turns the outbox into `EmailNotifications` (existing rows are copied, not lost) and adds
`OrderStatusHistories`, `OrderChangeRequests` and the customer product-update opt-in flag.
`20270101203134_AdminEmailApplicationSettings` adds `ApplicationSettings` with a unique `SettingKey`. On first startup, the server copies
`AdminSeed:Email` into the active `AdminEmail` row if the database has no such setting; later startups never overwrite the database value.
The initial admin is created only when that email has no account. An existing customer is never silently promoted.

## Configuration

Everything is bound from configuration; override any key with user-secrets, environment variables (`Section__Key`) or
`appsettings.{Environment}.json`. Samples ship in `appsettings.json`, `appsettings.Development.json`, `appsettings.Production.json`.

| Section | Keys (defaults) |
|---|---|
| `ConnectionStrings:DefaultConnection` | LocalDB `BakeryDb` |
| `Jwt` | `Issuer`, `Audience`, **`SigningKey`** (≥ 32 chars, required – startup fails otherwise), `AccessTokenMinutes` (60) |
| `AdminSeed` | `FullName`, `Email` (bootstrap only; copied to SQL once), `MobileNumber`, **`Password`** (secret, no default) |
| `Catalog:InitialProducts` | Starter products (`Name`, `Category`, `Unit`); no prices or quantities |
| `Database` | `Initialization` = `Migrate` \| `EnsureCreated` \| `None`; `SeedData` (true) |
| `Email` | `Host`, `Port` (587), `UseTls` (true), `Username`, `Password`, `FromAddress`, `FromName` |
| `Notifications` | `FrontendBaseUrl` (links in emails), `BusinessName`, optional `ContactEmail` / `ContactPhone` (email footer), `PublicApiBaseUrl` (enables product images in admin emails), `TimeZoneId` (`Asia/Kolkata`) / `TimeZoneLabel` (`IST`), `ProductEvents:{Enabled, ProductCreated, PriceChanged, AvailabilityChanged}` (true) and `StockUpdated` (false) |
| `Outbox` (email queue worker) | `Enabled`, `PollIntervalSeconds` (10), `BatchSize` (20), `MaxAttempts` (6), `BaseRetryDelaySeconds` (60), `LockSeconds` (300) |
| `Delivery` | `FlatCharge` (40), `FreeDeliveryThreshold` (500) |
| `ImageUpload` | `MaxFileSizeBytes` (2 MB), `MaxImagesPerProduct` (5), `StorageRoot` (`uploads`), `PublicBasePath` (`/uploads`) |
| `Cors:AllowedOrigins` | Angular origin(s), e.g. `http://localhost:4200` |
| `RateLimiting` | `AuthPermitLimit` (10), `AuthWindowSeconds` (60), `ContactPermitLimit` (5), `ContactWindowSeconds` (60) |
| `Swagger:Enabled` | true in Development only |
| `Serilog` | Console + rolling file `logs/bakery-.log` |

Example environment-variable setup for production:

```
ASPNETCORE_ENVIRONMENT=Production
ConnectionStrings__DefaultConnection=Server=...;Database=BakeryDb;User Id=...;Password=...;Encrypt=True
Jwt__SigningKey=<random 64+ char secret>
AdminSeed__Email=owner@yourbakery.com       # bootstrap only; SQL ApplicationSettings is authoritative after first setup
AdminSeed__Password=<secret>
Email__Host=smtp.example.com  Email__Username=...  Email__Password=<secret>  Email__FromAddress=orders@yourbakery.com
Notifications__PublicApiBaseUrl=https://api.yourbakery.com
Notifications__FrontendBaseUrl=https://www.homemadebakery.com
Cors__AllowedOrigins__0=https://victorious-dune-0ceb9bb00.5.azurestaticapps.net
Cors__AllowedOrigins__1=https://www.homemadebakery.com
Cors__AllowedOrigins__2=https://homemadebakery.com
Database__Initialization=Migrate        # or run `dotnet ef database update` / the SQL script as a release step
```

Admin email changes use `PUT /api/admin/settings/admin-email` with `{ "email": "..." }`. The recipient must already be an active
Customer; only the currently authorized admin can transfer the Admin role. The new admin must sign in again for a token with the new role.
Public customer enquiries are accepted at `POST /api/contact/enquiries` and queued through the same durable email outbox.

For the production frontend, use `https://homemadebakery.com` as the primary Static Web Apps custom domain and add `www` as a secondary
hostname. Configure the root TXT validation record and apex alias/A record plus `www` CNAME in public DNS, then add both hostnames in
Azure Static Web Apps; Azure provisions managed HTTPS after verification. The registrar must delegate to the Azure DNS nameservers if
the Azure DNS zone is used. The API remains on its Azure App Service hostname unless a separate API custom domain is configured.
`staticwebapp.config.json` retains the SPA fallback; it does not perform a host-based redirect from the generated Azure hostname.

Production notes: persist ASP.NET Data Protection keys (password-reset tokens depend on them) when running more than one instance
or in containers; put `uploads/` on durable storage (or swap `IImageStorage` for blob storage); terminate TLS in front of Kestrel.

## Build and test

```powershell
dotnet build Bakery.slnx
dotnet test  Bakery.slnx
```

Latest result: **Build succeeded (0 warnings, 0 errors); 178 tests passed, 0 failed.** Angular production build also succeeds, with 166 frontend tests passing.

Tests use SQLite in-memory (via `WebApplicationFactory`) and a fake SMTP sender, so no external services are needed. Coverage:

| Area | Tests |
|---|---|
| Registration / login / profile / logout / forgot + reset password, lockout, hashing, role-escalation attempt | `AuthTests`, `ValidatorTests` |
| Authorization (anonymous 401, wrong role 403, ownership 404) | all integration classes |
| Product CRUD, search, stock set/adjust, ingredients, SQL-injection payloads, Swagger generation | `ProductTests` |
| Customisation per product, inactive options hidden, backend selection rules | `ProductTests`, `CartTests`, `CustomisationRulesTests` |
| Image validation (magic bytes, spoofed name/type, size, count, random file names, delete) | `ProductTests`, `ImageSignatureTests` |
| Cart (server-side totals/delivery, merge, stock, price injection, invalid items, ownership) | `CartTests`, `DeliveryPricingTests`, `CartDomainTests` |
| Addresses (default handling, ownership, validation, limit) | `AddressTests` |
| Checkout, snapshots/history preservation, atomic rollback, last-unit race, cancel/restock, status flow, dashboard | `OrderTests`, `OrderDomainTests` |
| Email queue (content, HTML encoding, failure ≠ lost order, retry/backoff, no duplicates, permanent failure, worker lock) | `OrderTests`, `EmailNotificationTests` |
| Two-way notifications: order placed (admin + customer), every status, cancellation, admin edits (before/after, stock), customer requests + approve/reject, product opt-in, audit trail, email log, SMTP-password redaction, admin-only access | `OrderEmailTests` |

Additionally verified manually against a real **SQL Server LocalDB** database (then removed): migrations applied from scratch, admin seeded,
**15 parallel checkouts of a 5-unit product → exactly 5 orders succeeded, 10 got 409, stock ended at 0**, and real SMTP delivery through MailKit
(admin + customer message delivered once each by the outbox worker).

## Security summary

* Identity password hashing (PBKDF2), lockout, password policy; JWT validated for issuer/audience/signature/lifetime; logout revokes the `jti`;
  tokens issued before a password reset are rejected (security-stamp check). There are exactly two roles and one active SQL-configured Admin.
  Registration always creates a Customer, the active admin address is reserved (409), and startup never promotes an existing Customer.
  `AdminOnly` requires the Admin role, the active email from `ApplicationSettings`, and a changed initial password. The initial password is read from configuration, hashed with the Identity hasher,
  and flagged `MustChangePassword` (carried as a JWT claim) until `change-password` succeeds, which also invalidates the old token.
* Role policies on every controller; customers can only read/modify their own cart, addresses and orders (queries are filtered by the token's user id).
* Prices, totals, delivery charge and stock are always recomputed on the server; customisation is validated against the product's configuration.
* Image uploads are verified by content signature, size-limited, stored under generated names, and served with `nosniff`.
* EF Core parameterised queries only; global exception middleware returns generic 500s with a trace id (no stack traces or internals).
* Rate limiting on register/login/forgot/reset; forgot-password never reveals whether an account exists; secrets only via configuration.

## Design decisions worth knowing

* **Stock**: one atomic conditional `UPDATE` per product inside the checkout transaction (plus a DB check constraint) – no oversell under concurrency.
* **Email queue** (`EmailNotifications`, the transactional outbox): at-least-once delivery with deduplication keys and message locks; a crash between "SMTP accepted" and "marked sent" could in theory resend one email.
* **Soft delete** for products so historical orders/carts stay intact.
* **Payment**: only `CashOnDelivery` is implemented (marked `Paid` on delivery); `PaymentMethod`/`PaymentStatus` are ready for an online gateway.
* No refresh tokens: short-lived access tokens, re-login on expiry.
