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
| 429 | Auth endpoints rate-limited (default 10 requests/minute/IP) |

---

## Module 1 – Authentication

| Method & path | Auth | Body → Response |
|---|---|---|
| `POST /api/auth/register` | – | `{ fullName, email, mobileNumber, password, confirmPassword }` → **201** `AuthResponse` |
| `POST /api/auth/login` | – | `{ email, password }` → **200** `AuthResponse` |
| `POST /api/auth/logout` | any | – → **204** (current token is revoked) |
| `POST /api/auth/change-password` | any | `{ currentPassword, newPassword, confirmPassword }` → **200** `AuthResponse` (fresh token; old tokens are invalidated) |
| `POST /api/auth/forgot-password` | – | `{ email }` → **200** `{ message }` (identical whether or not the account exists) |
| `POST /api/auth/reset-password` | – | `{ email, token, newPassword, confirmPassword }` → **200** `{ message }` |
| `GET /api/auth/profile` | any | → `{ id, fullName, email, mobileNumber, roles[] }` |

`AuthResponse = { accessToken, tokenType: "Bearer", expiresAtUtc, user: Profile }`

* Registration **always** creates a `Customer`; role fields in the body are ignored. The admin email `mantini.csn@gmail.com` is reserved (409).
* There is exactly one Admin (`mantini.csn@gmail.com`). `profile.mustChangePassword` / `user.mustChangePassword` is `true` for the seeded admin until
  `change-password` is called; while true **all admin endpoints return 403**. The Angular app should route the admin to a change-password screen.
* Mobile: Indian numbers `6-9XXXXXXXXX` (also accepts `+91`, `91`, `0` prefixes); stored as 10 digits. Email/mobile are unique (409).
* Password: ≥ 8 chars with upper, lower, digit and special character. 5 failed logins lock the account for 15 minutes.
* Reset email contains `{FrontendBaseUrl}/reset-password?email=<email>&token=<token>`. The Angular route must read both
  query parameters and call `reset-password`. Tokens are single-use and valid for 1 hour. A successful reset invalidates all
  previously issued JWTs.
* Access tokens expire after `Jwt:AccessTokenMinutes` (default 60). There is no refresh token: the client logs in again on 401.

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

Customer:

| Method & path | Notes |
|---|---|
| `POST /api/orders` | `{ addressId, paymentMethod?: "CashOnDelivery" }` → 201 `OrderDto`. Uses the server-side cart. |
| `GET /api/orders?page&pageSize` | Own history, newest first → paged `OrderSummaryDto` |
| `GET /api/orders/{id}` | Own order detail (404 for other customers' orders) |

Admin:

| Method & path | Notes |
|---|---|
| `GET /api/admin/orders?status&from&to&search&page&pageSize` | `search` matches order number, customer name, mobile, email |
| `GET /api/admin/orders/{id}` | Full detail incl. customer contact and `allowedNextStatuses` |
| `PATCH /api/admin/orders/{id}/status` | `{ status }` |

Status flow: `Pending → Confirmed → Preparing → Ready → OutForDelivery → Delivered`; `Cancelled` is allowed from any non-terminal state and
returns the reserved stock exactly once. `Delivered` marks a cash-on-delivery payment `Paid`. Invalid moves → 422.

`OrderDto = { id, orderNumber ("HMB-yyyyMMdd-XXXXXX"), orderDate, orderStatus, paymentMethod, paymentStatus, customer{customerId,name,email,mobileNumber}, deliveryAddress{...}, subTotal, deliveryCharge, totalAmount, items[], allowedNextStatuses[] }`;
`item = { productId, productName, unitPrice, quantity, lineTotal, ingredients, customisations[{group,option}], specialInstructions }`
— all values are the snapshot taken at order time and never change when the catalogue changes.

The admin notification e-mail is sent to `mantini.csn@gmail.com` with subject `New Bakery Order Received - <OrderNumber>` and contains the order number,
customer name/email/mobile, products with quantities, prices, ingredients, customisation and instructions, delivery address, subtotal,
delivery charge, total and order date. The customer receives a confirmation with the same details.

Placing an order is one SQL transaction: re-validate cart → atomically decrement stock (`UPDATE … WHERE AvailableQuantity >= qty`) →
create order → clear cart → queue emails. Any failure rolls everything back (409 "Insufficient stock…" when someone else bought the last units).

## Module 7 – Email notifications

On order placement two outbox rows (admin + customer) are written in the **same transaction** as the order, each with a unique
deduplication key. A background worker sends them via SMTP, retries with exponential backoff (default 1, 2, 4, … minutes, 6 attempts,
then marked failed and logged at Error level) and uses a lock so parallel workers never send the same message twice.
Email failures never affect the order. Password-reset emails use the same mechanism.

## Module 8 – Admin dashboard

`GET /api/admin/dashboard` →
`{ totalProducts, availableProducts, outOfStockProducts, totalOrders, pendingOrders, confirmedOrders, deliveredOrders, recentOrders[OrderSummaryDto] }`

`OrderSummaryDto = { id, orderNumber, orderDate, orderStatus, paymentStatus, customerName, itemCount, totalAmount }`

## Misc

`GET /health` → `{ "status": "Healthy" }`
