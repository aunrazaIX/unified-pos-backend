# Loyalty endpoint changes: before (tristar-loyalty-app) and after (Unified POS)

Audience: front-end developers moving the loyalty customer app and the admin/register screens to the Unified POS backend.

## 1. Rules that apply to every endpoint

- **Prefix.** Every loyalty route now lives under `/api/v1/loyalty`. The old prefix `/api/v1/pos` and `/api/v1/auth` already exist in the POS API for other purposes, which is why the prefix was added.
- **Bodies are unchanged.** Request and response bodies keep the loyalty shape: snake_case JSON and errors as `{"error": {"code", "message", "fields"}}`. Only the URL changes, apart from the login call (section 3).
- **Organization.** There is one loyalty program per organization.
  - Staff calls: the organization comes from the staff token. Send nothing extra.
  - Customer calls made before sign-in (register, login start, public stores and promotions): send `organization_id`.
- **Staff sign-in.** The old `POST /api/v1/auth/staff/login` is gone. Staff sign in with the POS login `POST /api/v1/auth/login` and use that token on `/loyalty/pos/*` and `/loyalty/admin/*`.
- **Customer token.** The customer token is a separate JWT. It is accepted only by `/api/v1/loyalty/me/*`. Staff tokens are refused there, and customer tokens are refused on staff routes.
- **Roles.**
  - `/loyalty/pos/*`: Owner, Admin, Manager, Cashier.
  - `/loyalty/admin/*`: Owner, Admin, Manager. Actions marked "Owner/Admin" below are limited to those two roles.
  - Managers are limited to their selected store, and cashiers to their assigned stores.

## 2. Endpoint mapping

### 2.1 Customer sign-up and login (no token)

| Before | After | Notes |
|---|---|---|
| `POST /api/v1/auth/register/start` | `POST /api/v1/loyalty/auth/register/start` | Add `organization_id` to the body |
| `POST /api/v1/auth/register/verify` | `POST /api/v1/loyalty/auth/register/verify` | Add `organization_id`. Returns the customer token in the loyalty (snake_case) shape |
| `POST /api/v1/auth/login/start` | `POST /api/v1/loyalty/auth/login/start` | Add `organization_id` |
| `POST /api/v1/auth/login/verify` | `POST /api/v1/auth/login` | Different endpoint and a different response. See section 3 |
| `POST /api/v1/auth/staff/login` | `POST /api/v1/auth/login` | The normal POS login. No change to its body |

### 2.2 Customer app (customer token)

| Before | After |
|---|---|
| `GET /api/v1/me` | `GET /api/v1/loyalty/me` |
| `PATCH /api/v1/me` | `PATCH /api/v1/loyalty/me` |
| `GET /api/v1/me/wallet` | `GET /api/v1/loyalty/me/wallet` |
| `GET /api/v1/me/activity` | `GET /api/v1/loyalty/me/activity` |
| `GET /api/v1/me/raffle` | `GET /api/v1/loyalty/me/raffle` |
| `GET /api/v1/me/notifications` | `GET /api/v1/loyalty/me/notifications` |
| `POST /api/v1/me/notifications/{id}/read` | `POST /api/v1/loyalty/me/notifications/{id}/read` |
| `POST /api/v1/me/geofence-events` | `POST /api/v1/loyalty/me/geofence-events` |

### 2.3 Public reads (no token)

| Before | After |
|---|---|
| `GET /api/v1/stores` | `GET /api/v1/loyalty/stores?organization_id={id}` |
| `GET /api/v1/promotions` | `GET /api/v1/loyalty/promotions?organization_id={id}&store_id={id}` (`store_id` is optional) |

### 2.4 Register (staff POS token)

| Before | After | Notes |
|---|---|---|
| `GET /api/v1/pos/customers/lookup` | `GET /api/v1/loyalty/pos/customers/lookup` | |
| `POST /api/v1/pos/transactions/quote` | `POST /api/v1/loyalty/pos/transactions/quote` | |
| `POST /api/v1/pos/transactions` | `POST /api/v1/loyalty/pos/transactions` | Stored with source `realtime` |
| `POST /api/v1/pos/transactions/{id}/void` | `POST /api/v1/loyalty/pos/transactions/{id}/void` | |
| `GET /api/v1/pos/transactions` | `GET /api/v1/loyalty/pos/transactions` | |
| `GET /api/v1/pos/products` | Removed | The register uses the POS catalog (`/api/v1/catalog`). Sale lines still carry `sku`, `description`, `category`, `qty`, `unit_price_cents` |

The loyalty commit stays a separate call from the POS checkout, as it was in the loyalty app.

### 2.5 Admin (staff POS token)

| Before | After | Who |
|---|---|---|
| `GET /api/v1/admin/settings` | `GET /api/v1/loyalty/admin/settings` | Owner/Admin |
| `PUT /api/v1/admin/settings` | `PUT /api/v1/loyalty/admin/settings` | Owner/Admin. Settings are per organization |
| `GET /api/v1/admin/stores` | `GET /api/v1/loyalty/admin/stores` | Manager and above. Returns the organization's POS stores plus `code`, `is_pilot`, `geofence_radius_m` (`code` is null until set) |
| `GET /api/v1/admin/stores/{id}` | `GET /api/v1/loyalty/admin/stores/{id}` | Manager and above |
| `PUT /api/v1/admin/stores/{id}` | `PUT /api/v1/loyalty/admin/stores/{id}` | Owner/Admin. Body is now only `code`, `geofence_radius_m`, `is_pilot` |
| `POST /api/v1/admin/stores` | Removed | Create stores as POS locations |
| `DELETE /api/v1/admin/stores/{id}` | Removed | Deactivate the POS location instead |
| `GET /api/v1/admin/customers` | `GET /api/v1/loyalty/admin/customers` | Manager and above |
| `GET /api/v1/admin/customers/{id}` | `GET /api/v1/loyalty/admin/customers/{id}` | Manager and above |
| `POST /api/v1/admin/customers/{id}/adjustments` | `POST /api/v1/loyalty/admin/customers/{id}/adjustments` | Manager and above |
| `GET /api/v1/admin/refund-exceptions` | `GET /api/v1/loyalty/admin/refund-exceptions` | Manager and above |
| `POST /api/v1/admin/refund-exceptions` | `POST /api/v1/loyalty/admin/refund-exceptions` | Manager and above |
| `POST /api/v1/admin/refund-exceptions/{id}/approve` | `POST /api/v1/loyalty/admin/refund-exceptions/{id}/approve` | Owner/Admin |
| `POST /api/v1/admin/refund-exceptions/{id}/reject` | `POST /api/v1/loyalty/admin/refund-exceptions/{id}/reject` | Owner/Admin |
| `GET /api/v1/admin/promotions` | `GET /api/v1/loyalty/admin/promotions` | Owner/Admin |
| `POST /api/v1/admin/promotions` | `POST /api/v1/loyalty/admin/promotions` | Owner/Admin |
| `GET /api/v1/admin/promotions/{id}` | `GET /api/v1/loyalty/admin/promotions/{id}` | Owner/Admin |
| `PUT /api/v1/admin/promotions/{id}` | `PUT /api/v1/loyalty/admin/promotions/{id}` | Owner/Admin |
| `DELETE /api/v1/admin/promotions/{id}` | `DELETE /api/v1/loyalty/admin/promotions/{id}` | Owner/Admin. Deactivates the promotion |
| `GET /api/v1/admin/raffles` | `GET /api/v1/loyalty/admin/raffles` | Owner/Admin |
| `GET /api/v1/admin/raffles/{id}/entries` | `GET /api/v1/loyalty/admin/raffles/{id}/entries` | Owner/Admin |
| `POST /api/v1/admin/raffles/{id}/draw` | `POST /api/v1/loyalty/admin/raffles/{id}/draw` | Owner/Admin |
| `GET /api/v1/admin/ledger/check` | `GET /api/v1/loyalty/admin/ledger/check` | Owner/Admin |
| `GET /api/v1/admin/reports/summary` | `GET /api/v1/loyalty/admin/reports/summary` | Manager and above |
| `POST /api/v1/admin/jobs/{name}/run` | `POST /api/v1/loyalty/admin/jobs/{name}/run` | Owner/Admin. Names: `expire_points`, `close_raffle_periods`, `send_expiry_reminders` |

Note: "Manager and above" means Owner, Admin and Manager. A few of these admin actions have extra checks inside the service (for example, a manager only sees their own store), so a 403 is possible even with a valid role.

### 2.6 Not ported

| Before | Reason |
|---|---|
| `/api/v1/demo/*` | Demo mode is not part of the port |
| `GET /api/v1/pos/products` | Replaced by the POS catalog |
| `POST /api/v1/admin/stores`, `DELETE /api/v1/admin/stores/{id}` | Stores are POS locations |

## 3. Customer login (the one real behaviour change)

Before: `POST /api/v1/auth/login/verify` with the phone and code, answering in the loyalty format.

After: `POST /api/v1/auth/login` (the POS login) with `isCustomer: true`:

```json
{
  "isCustomer": true,
  "organizationId": "<organization guid>",
  "phone": "+923001234567",
  "code": "123456"
}
```

The flow is: call `POST /api/v1/loyalty/auth/login/start` first (with `organization_id` and the phone), then send the code to `/api/v1/auth/login`.

Because this is a POS endpoint, it answers in the POS envelope with camelCase names, not the loyalty format:

```json
{
  "success": true,
  "data": {
    "accessToken": "...",
    "tokenType": "Bearer",
    "expiresAt": "2026-12-17T12:00:00Z",
    "customer": { }
  }
}
```

Errors on this endpoint are POS problem details. The loyalty error code is in the `code` field (`OTP_INVALID`, `OTP_EXPIRED`, `CUSTOMER_NOT_FOUND`, and so on).

The customer token lasts 60 minutes by default and is used only on `/api/v1/loyalty/me/*`.

## 4. What the front end has to do

1. Add the `/loyalty` segment to every URL in sections 2.1 to 2.5 (and drop the old `/api/v1/pos` and `/api/v1/auth` loyalty paths).
2. Send `organization_id` on register, login start, public stores and public promotions.
3. Change customer login to `POST /api/v1/auth/login` with `isCustomer: true`, and read the camelCase POS response.
4. Remove the separate staff login and use the POS login and token.
5. Remove calls to `pos/products`, `admin/stores` create and delete, and `demo/*`.
6. In the store edit screen, send only `code`, `geofence_radius_m` and `is_pilot`. Edit the name, address and coordinates on the POS location.

## 5. Configuration notes

- OTP provider: `Loyalty:Otp:Provider` is `Mock` outside Production (the code is `123456` and it is returned as `demo_code`) and `None` in Production, where sending a code fails until a real SMS provider is added.
- Scheduled jobs run inside the API. `Loyalty:Jobs:Enabled` (default true) and `Loyalty:Jobs:PollMinutes` (default 15) control them.
