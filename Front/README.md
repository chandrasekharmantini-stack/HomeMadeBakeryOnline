# Homemade Bakery – Angular storefront & admin

Angular 20 (standalone components, signals, lazy routes), Angular Material, SCSS, Reactive Forms, RxJS.
It consumes the ASP.NET Core API in [`../API`](../API) (contract: [`../API/docs/API.md`](../API/docs/API.md)).

## Run locally

Prerequisites: Node 20.19+ (tested on 22), the API running on `http://localhost:5143`.

```powershell
# 1. API (separate terminal) – needs an admin account for the admin console, e.g.:
cd ..\API\src\Bakery.API
$env:AdminSeed__Email = "admin@bakery.local"
$env:AdminSeed__MobileNumber = "9000000000"
$env:AdminSeed__Password = "<strong password>"
$env:Database__Initialization = "Migrate"   # first run only
dotnet run --launch-profile http

# 2. Front end
cd ..\..\..\Front
npm install
npm start            # http://localhost:4200
```

The API's CORS policy already allows `http://localhost:4200`. The API base URL is configured in
[`src/environments/environment.development.ts`](src/environments/environment.development.ts) (dev) and
[`environment.ts`](src/environments/environment.ts) (production build) – change it for other hosts.

| Command | Purpose |
|---|---|
| `npm start` | Dev server on port 4200 |
| `npm run build` | Production build into `dist/homemade-bakery` |
| `npm test` | Karma/Jasmine unit tests (watch mode) |
| `npx ng test --watch=false --browsers=ChromeHeadless` | Single CI-style test run |

Customers register at `/register`. The Admin account comes from the API's `AdminSeed` settings; admins
land on `/admin`, customers on `/`.

## Structure

```text
src/app/
  core/        services (Auth, Product, Cart, Address, Order, Admin, Notification, QuickAdd), guards, interceptor, branding config
  shared/      models, pipes, utils (form validators, API error mapping), reusable components
  features/    layout, auth, home, products, cart, addresses, checkout, orders, admin
  testing/     test factories and DOM helpers
  app.routes.ts
```

## Security model

* JWT is kept in `localStorage` (the API has no refresh token / cookie flow). The interceptor sends it only to the API origin,
  signs the user out on expiry (timer + 401) and reports 403.
* `authGuard`, `customerGuard`, `adminGuard`, `guestGuard` protect routes; the whole `/admin` tree is behind `adminGuard`.
  These guards are a convenience only – every permission is enforced by the API.
* `returnUrl` after login is restricted to same-site paths that match the user's role.

## Known gaps / API coordination

* **Product photos**: no bakery photographs were present in the repository. Product images come from the API (`images[].url`,
  uploaded in *Admin → Products*); products without a photo show a branded placeholder.
* **Short description on cards**: `GET /api/products` (list) does not return a description, so cards show category and unit;
  the description is on the details page. Adding `shortDescription` to `ProductListItemDto` would enable it.
* **Price sorting**: the API has no sort parameter, so the shop loads all matching products (pages of 100) and sorts/paginates
  client-side. A server-side `sort` parameter would scale better.
* **My Orders list** shows product names by fetching each order on the page, because `OrderSummaryDto` only has `itemCount`.
* **Contact Us** retains the bakery's contact details from [`src/app/core/bakery.config.ts`](src/app/core/bakery.config.ts) and submits validated
  enquiries to the API email outbox.
* Guests can browse; adding to the cart requires a customer login (cart endpoints are customer-only).

## Production domain

The production build uses the Azure App Service API URL in `src/environments/environment.ts`; development remains on localhost.
`https://www.homemadebakery.com` is the preferred production hostname; the root hostname and generated Azure hostname remain supported until the
custom domain is verified. Production CORS allows all three origins. Email links use the `www` hostname. Azure Static Web Apps routing rules are
path-based, so `staticwebapp.config.json` preserves SPA refresh/deep-link fallback while `index.html` redirects the root and generated Azure
hostnames to `www` once that domain is active.

The Azure DNS zone already contains an apex A alias to the Static Web App, an apex TXT validation record, and a `www` CNAME to
`victorious-dune-0ceb9bb00.5.azurestaticapps.net`. At the registrar, delegate the domain to the zone's Azure nameservers:

```text
ns1-05.azure-dns.com
ns2-05.azure-dns.net
ns3-05.azure-dns.org
ns4-05.azure-dns.info
```

Before changing nameservers, copy any other records required by the domain (for example, MX, DKIM, or verification records) into the Azure DNS
zone. Then add `www.homemadebakery.com` under the Static Web App's Custom domains and wait for DNS validation and managed HTTPS before deploying
the canonical-host redirect.
