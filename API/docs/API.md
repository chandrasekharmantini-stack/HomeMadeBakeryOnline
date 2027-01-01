# API Reference (v1)

Base URL (local): `http://localhost:5143`. Interactive docs: `/swagger` (enabled in Development). The machine-readable
contract is exported in [openapi.v1.json](./openapi.v1.json) — hand this file to the Angular developer / client generator.

## Conventions

| Topic | Rule |
|---|---|
| Auth | `Authorization: Bearer <accessToken>` (JWT from register/login). Roles: `Admin`, `Customer`. |
| JSON | camelCase properties; enums are **strings** (`"Pending"`, `"Home"`); timestamps are UTC ISO-8601. |
| Money | Decimal rupees, 2 dp. **All prices/totals are computed by the server; any price fields sent by the client are ignored.** |
| Paging | `?page=1&pageSize=20` (max 100) → `{ items, page, pageSize, totalCount, totalPages }` |
| Images | Served at `/uploads/<generated-name>`; product DTOs expose them as `images[].url` (prefix with API base URL). |
| Errors | RFC 7807 `application/problem+json` with `status`, `title`, `detail`, `traceId`. Validation errors (400) add `errors: { fieldName: [messages] }`. |

| Status | Meaning |
|---|---|
| 400 | Validation failed (`errors` dictionary) |
| 401 | Missing/invalid/expired/revoked token, or bad login |
| 403 | Authenticated but wrong role |
| 404 | Not found (also returned for other customers' addresses/orders/cart items – ownership is never revealed) |
| 409 | Conflict: duplicate email/mobile, insufficient stock, duplicate group/option name, concurrent modification |
| 422 | Business rule violated: empty cart, unavailable product, invalid order status transition, address limit |
| 429 | Auth endpoints rate-limited (default 10 requests/minute/IP); contact enquiries (default 5/minute/IP) |

---

## Module 1 – Authentication

| Method & path | Auth | Body → Response |
|---|---|---|
| `POST /api/auth/register` | – | `{ fullName, email, mobileNumber, password, confirmPassword, productUpdatesOptIn? }` → **201** `AuthResponse` |
| `POST /api/auth/login` | – | `{ email, password }` → **200** `AuthResponse` |
| `POST /api/auth/logout` | any | – → **204** (current token is revoked) |
| `POST /api/auth/change-password` | any | `{ currentPassword, newPassword, confirmPassword }` → **200** `AuthResponse` (fresh token; old tokens are invalidated) |
| `POST /api/auth/forgot-password` | – | `{ email }` → **200** `{ message }` (identical whether or not the account exists) |
| `POST /api/auth/reset-password` | – | `{ email, token, newPassword, confirmPassword }` → **200** `{ message }` |
| `GET /api/auth/profile` | any | → `{ id, fullName, email, mobileNumber, roles[], mustChangePassword, productUpdatesOptIn }` |
| `PUT /api/auth/profile/preferences` | any | `{ productUpdates }` → profile (opt in/out of product update emails) |

`AuthResponse = { accessToken, tokenType: "Bearer", expiresAtUtc, user: Profile }`

* Registration **always** creates a `Customer`; role fields in the body are ignored. The active SQL `ApplicationSettings.AdminEmail` is reserved (409).
* Admin-only endpoints require the configured email, the `Admin` role and a changed initial password. The database email can be read/changed by the current admin using
  `GET /api/admin/settings/admin-email` and `PUT /api/admin/settings/admin-email` with `{ "email" }`. A transfer is allowed only to an existing active Customer;
  registering with an email never grants admin access. The new admin must sign in again after a transfer.
* `profile.mustChangePassword` / `user.mustChangePassword` is `true` for a newly seeded admin until
  `change-password` is called; while true **all admin endpoints return 403**. The Angular app should route the admin to a change-password screen.
* Mobile: Indian numbers `6-9XXXXXXXXX` (also accepts `+91`, `91`, `0` prefixes); stored as 10 digits. Email/mobile are unique (409).
* Password: ≥ 8 chars with upper, lower, digit and special character. 5 failed logins lock the account for 15 minutes.
* Reset email contains `{FrontendBaseUrl}/reset-password?email=<email>&token=<token>`. The Angular route must read both
  query parameters and call `reset-password`. Tokens are single-use and valid for 1 hour. A successful reset invalidates all
  previously issued JWTs.
* Access tokens expire after `Jwt:AccessTokenMinutes` (default 60). There is no refresh token: the client logs in again on 401.

## Public contact enquiry

| Method & path | Auth | Body → Response |
|---|---|---|
| `POST /api/contact/enquiries` | – | `{ fullName, email, phone?, message }` → **202** `{ message }` |

Enquiries are validated, rate-limited per IP (default 5/minute) and queued for the active database-configured admin. SMTP credentials are
required for actual delivery; without them, the outbox retries and records failures.

## Module 2 – Products (public read, Admin write)

| Method & path | Auth | Notes |
|---|---|---|
| `GET /api/categories` | – | The 5 seeded categories `[ { id, name } ]` |
| `GET /api/products?categoryId&search&page&pageSize` | – | Customers/anonymous: available products only. Admin: all (not deleted). |
| `GET /api/products/{id}` | – | Detail incl. `ingredients[]`, `images[]`, `customisationGroups[]` (customers see only active options). |
| `POST /api/products` | Admin | `SaveProductRequest` → 201 `ProductDto` |
| `PUT /api/products/{id}` | Admin | `SaveProductRequest` (full replace; `ingredients: null` leaves ingredients unchanged) |
| `DELETE /api/products/{id}` | Admin | Soft delete (order history keeps its snapshot) → 204 |
| `PATCH /api/products/{id}/stock` | Admin | `{ availableQuantity? , adjustBy? , isAvailable? }` – send exactly one of the first two. `adjustBy` is atomic and returns 409 if stock would go negative. |
| `PUT /api/products/{id}/ingredients` | Admin | `{ ingredients: ["Wheat flour", ...] }` |
| `POST /api/products/{id}/images` | Admin | `multipart/form-data`: `file` (+ optional `isPrimary`). JPEG/PNG/WebP only. |
| `DELETE /api/products/{id}/images/{imageId}` | Admin | 204 |

**Description:** optional free text stored as `nvarchar(max)` (no truncation). Values are trimmed; a blank value is stored as `null`; more than 20,000 characters is rejected with 400 `errors.description` (never truncated). On `PUT`, **omitting `description` (or sending `null`) keeps the stored description**; sending `""` clears it. Both `GET /api/products` items and `GET /api/products/{id}` return the full `description` (`null` when none).

`SaveProductRequest = { name, description?, categoryId, price, availableQuantity, unit, isAvailable, allowSpecialInstructions, ingredients?: string[] }`

`ProductDto = { id, name, description, categoryId, categoryName, price, availableQuantity, unit, isAvailable, inStock, allowSpecialInstructions, ingredients[], images[{id,url,isPrimary}], productImage (primary image url), customisationGroups[], createdAt, updatedAt }`

Starter products are created once on an empty catalogue as unavailable with price 0 and stock 0 (admin sets real values).

Image rules: max size from `ImageUpload:MaxFileSizeBytes` (default 2 MB), max `ImageUpload:MaxImagesPerProduct` (5). The file **content** is
checked against JPEG/PNG/WebP signatures and must match the declared `Content-Type`; the client file name/extension is never used –
files are stored under a random name outside any user-controlled path. Violations → 400 `errors.file`.

## Module 3 – Ingredients & customisation (Admin configures, customers choose)

Customisation is configured **per product**; a product only exposes the groups the admin added to it
(e.g. a salty biscuit may offer "Salt level" but no sugar options; "Sugar-Free" appears only if added).

| Method & path | Body |
|---|---|
| `POST /api/products/{pid}/customisation-groups` | `{ name, isRequired, sortOrder, options?: [{ name, sortOrder }] }` → 201 `CustomisationGroupDto` |
| `PUT /api/products/{pid}/customisation-groups/{gid}` | `{ name, isRequired, sortOrder }` |
| `DELETE /api/products/{pid}/customisation-groups/{gid}` | – |
| `POST /api/products/{pid}/customisation-groups/{gid}/options` | `{ name, sortOrder }` |
| `PUT /api/products/{pid}/customisation-groups/{gid}/options/{oid}` | `{ name, sortOrder, isActive }` (set `isActive:false` to hide an option) |
| `DELETE /api/products/{pid}/customisation-groups/{gid}/options/{oid}` | – |

`CustomisationGroupDto = { id, name, isRequired, sortOrder, options: [{ id, name, sortOrder, isActive }] }`

Selection rules enforced when adding to cart **and again at checkout**: every option must belong to the product and be active,
at most one option per group, every required group must have a selection, and `specialInstructions` (≤ 500 chars) is only accepted
when `allowSpecialInstructions` is true.

## Module 4 – Cart (Customer)

| Method & path | Body → Response |
|---|---|
| `GET /api/cart` | `CartDto` |
| `POST /api/cart/items` | `{ productId, quantity, optionIds?: int[], specialInstructions? }` → `CartDto` |
| `PUT /api/cart/items/{itemId}` | `{ quantity }` → `CartDto` |
| `DELETE /api/cart/items/{itemId}` | → `CartDto` |
| `DELETE /api/cart` | → empty `CartDto` |

`CartDto = { items[], itemCount, subTotal, deliveryCharge, totalAmount, hasIssues }`;
`item = { id, productId, productName, imageUrl, unit, unitPrice, quantity, lineTotal, availableQuantity, optionIds[], customisations[{group,option}], specialInstructions, isValid, issues[] }`

The cart always reflects the **current** catalogue price. `isValid=false` + `issues` signal items whose stock/availability/options
changed since they were added (checkout will refuse until fixed). Identical lines (same product + options + notes) are merged.
Delivery charge: `Delivery:FlatCharge` (₹40) unless subtotal ≥ `Delivery:FreeDeliveryThreshold` (₹500) → free. Max 50 per line.
The cart does not reserve stock; stock is reserved atomically at checkout.

## Module 5 – Addresses (Customer, own addresses only)

| Method & path | Notes |
|---|---|
| `GET /api/addresses` | Default address first |
| `GET /api/addresses/{id}` | |
| `POST /api/addresses` | `{ addressLine1, addressLine2?, city, state, pincode, landmark?, addressType: "Home"\|"Work"\|"Other", isDefault }` → 201. First address is always default. Max 10. |
| `PUT /api/addresses/{id}` | Same body. `isDefault:true` makes it the default. |
| `DELETE /api/addresses/{id}` | Deleting the default promotes the most recent remaining one. |
| `PUT /api/addresses/{id}/default` | Sets default |

Pincode: 6 digits, not starting with 0. A snapshot of the chosen address is stored on every order.

## Module 6 – Orders

Customer (role `Customer`; an order that belongs to someone else is always a 404):

| Method & path | Notes |
|---|---|
| `POST /api/orders` | `{ addressId, paymentMethod?: "CashOnDelivery" }` → 201 `OrderDto`. Uses the server-side cart. |
| `GET /api/orders/my-orders?page&pageSize` | Own history, newest first → paged `OrderSummaryDto` (`GET /api/orders` is an alias) |
| `GET /api/orders/{id}` | Own order detail |
| `POST /api/orders/{id}/cancellation-request` | `{ reason, requestedChanges? }` → 201 `OrderRequestDto`. Does **not** cancel the order. |
| `POST /api/orders/{id}/modification-request` | `{ reason, requestedChanges }` (`requestedChanges` required) → 201 `OrderRequestDto`. Does **not** change the order. |
| `GET /api/orders/{id}/requests` | Own requests for that order |

A second request of the same type while one is still pending → 409. Requests on `Delivered`/`Cancelled` orders → 422.

Admin (the single configured admin account; see Module 1):

| Method & path | Notes |
|---|---|
| `GET /api/admin/orders?status&from&to&search&page&pageSize` | `search` matches order number, customer name, mobile, email |
| `GET /api/admin/orders/{id}` | Full detail incl. customer contact and `allowedNextStatuses` |
| `PUT /api/admin/orders/{id}/status` | `{ status, remarks? }` → emails the customer. `PATCH` is accepted too. |
| `PUT /api/admin/orders/{id}` | `{ items?, deliveryAddress?, deliveryCharge?, reason? }` → edits an open order and emails the customer the changes |
| `GET /api/admin/orders/{id}/history` | Audit trail: `[{ previousStatus, newStatus, changedBy, remarks, changedAt }]` |
| `GET /api/admin/orders/{id}/requests` | Customer requests for the order |
| `PUT /api/admin/orders/{id}/requests/{requestId}` | `{ decision: "Approved" \| "Rejected", remarks? }` → emails the customer. Approving a cancellation cancels the order. |
| `GET /api/admin/email-notifications?orderId&status&page&pageSize` | Delivery log (`Pending`/`Sent`/`Failed`, attempts, error). Message bodies are never returned. |

Status flow: `Pending → Confirmed → Preparing → Ready → OutForDelivery → Delivered`; `Cancelled` is allowed from any non-terminal state and
returns the reserved stock exactly once. `Delivered` marks a cash-on-delivery payment `Paid`. Invalid moves (including repeating the current status) → 422.

**Editing an order** (`PUT /api/admin/orders/{id}`): only the parts you send change; `Delivered`/`Cancelled` orders cannot be edited (422).
`items` is the complete list of lines the order should have afterwards: `{ itemId, quantity, specialInstructions? }` keeps/updates an existing line
(`itemId` is `items[].id` from `OrderDto`; `null` instructions keep the current text, blank clears it), `{ productId, quantity, optionIds?, specialInstructions? }`
adds a product line at today's price (customisation rules apply), and lines you leave out are removed. Stock is adjusted atomically
(409 when it is insufficient). `deliveryCharge` replaces the charge; when omitted it is kept. The total is always recalculated by the server.
Sending an edit that changes nothing is a no-op (200, no history entry, no email).

`OrderDto = { id, orderNumber ("HMB-yyyyMMdd-XXXXXX"), orderDate, orderStatus, paymentMethod, paymentStatus, customer{customerId,name,email,mobileNumber}, deliveryAddress{...}, subTotal, deliveryCharge, totalAmount, items[], allowedNextStatuses[] }`;
`item = { id, productId, productName, unitPrice, quantity, lineTotal, ingredients, customisations[{group,option}], specialInstructions }`
— all values are the snapshot taken at order time and never change when the catalogue changes.
`OrderRequestDto = { id, orderId, orderNumber, type: "Cancellation" | "Modification", status: "Pending" | "Approved" | "Rejected", reason, requestedChanges, createdAt, decidedAt, adminRemarks }`.

Placing an order is one SQL transaction: re-validate cart → atomically decrement stock (`UPDATE … WHERE AvailableQuantity >= qty`) →
create order (with its first history entry) → clear cart → queue emails. Any failure rolls everything back (409 "Insufficient stock…" when someone else bought the last units).

## Module 7 – Email notifications

Every email is written to the `EmailNotifications` table in the **same transaction** as the change that triggers it, so an email exists if and only if
the change was saved. Each row has a unique deduplication key, which makes it impossible to queue the same notification twice. A hosted background worker
sends pending rows via SMTP, retries with exponential backoff (default 1, 2, 4, … minutes, 6 attempts, then `Failed` and logged at Error level) and uses a lock
so parallel workers never send the same message twice. Queued emails survive restarts. Email failures never affect the order.

| Event | To | Subject |
|---|---|---|
| Customer registers | Active admin from SQL `ApplicationSettings.AdminEmail` | `New customer registration` |
| Customer sends an enquiry | Active admin from SQL `ApplicationSettings.AdminEmail` | `New customer enquiry` |
| Customer places an order | Active admin from SQL `ApplicationSettings.AdminEmail` | `New Bakery Order Received - <OrderNumber>` |
| Customer places an order | The authenticated customer's email | `Your Homemade Bakery Order Has Been Received - <OrderNumber>` |
| Admin changes the status (any status) | Customer | `Your Bakery Order Status Updated - <OrderNumber>` |
| Admin cancels an order | Active admin from SQL `ApplicationSettings.AdminEmail` | `Order cancelled - <OrderNumber>` |
| An order payment status changes | Customer (within status email) and active admin | `Payment status changed - <OrderNumber>` (admin) |
| Admin edits an order | Customer | `Your Bakery Order Has Been Updated - <OrderNumber>` |
| Customer requests cancellation / modification | Admin | `Customer Order Update Request - <OrderNumber>` |
| Admin approves / rejects a request | Customer | `Your Bakery Order <Cancellation\|Modification> Request <Approved\|Rejected> - <OrderNumber>` |
| Product created / price / availability changed (stock edits optional) | Customers who **opted in** | `New at <Business>: <Product>`, `Price update: …`, `<Product> is available again` / `is currently unavailable` |
| Password reset | The account | `<Business>: reset your password` |

Customer order emails always go to the email on the authenticated account; no request body can supply a recipient. Admin emails resolve the active
email from SQL `ApplicationSettings` when each notification is queued.
Approving a cancellation sends the single decision email (not an additional status email). One product edit sends at most one email per subscriber.

**Product update emails are opt-in.** `PUT /api/auth/profile/preferences` with `{ productUpdates: true|false }` (or `productUpdatesOptIn` at registration)
controls them; the default is off. Which events send is configured under `Notifications:ProductEvents`.

The HTML templates (`EmailTemplateService`) are responsive, use the bakery branding (cream background, chocolate-brown headings), HTML-encode every dynamic value,
and show dates in `Notifications:TimeZoneId` (default `Asia/Kolkata`, shown as IST). Product images appear in the admin order email when `Notifications:PublicApiBaseUrl` is set.
## Module 8 – Admin dashboard

| Method & path | Auth | Body → Response |
|---|---|---|
| `GET /api/admin/settings/admin-email` | Admin | → `{ email }` (read from SQL `ApplicationSettings`) |
| `PUT /api/admin/settings/admin-email` | Admin | `{ email }` → `{ email }`; transfers the Admin role to an existing active Customer |

`GET /api/admin/dashboard` →
`{ totalProducts, availableProducts, outOfStockProducts, totalOrders, pendingOrders, confirmedOrders, deliveredOrders, recentOrders[OrderSummaryDto] }`

`OrderSummaryDto = { id, orderNumber, orderDate, orderStatus, paymentStatus, customerName, itemCount, totalAmount }`

## Misc

`GET /health` → `{ "status": "Healthy" }`
