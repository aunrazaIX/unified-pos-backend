# Loyalty port plan

Source: `tristar-loyalty-app` backend (.NET 10, EF Core, SQL Server). Goal: the same business rules and the same
endpoints, running inside this solution, one loyalty program per organization. Backend only.

## Mapping

| Loyalty concept | In Unified POS |
|---|---|
| `Customer` (self-registered) | POS `Customer` (the account) + `LoyaltyMember` (member code, verified phone, opt-ins, push token). Signing up claims an existing POS customer with the same phone in that organization, or creates one. |
| `Store` | POS `Location` + `LoyaltyStoreProfile` (code, geofence radius, pilot flag). Name, address and coordinates stay on the location. |
| `StaffUser` / staff login | POS `User` and the existing `/api/v1/auth/login`. Cashier maps to Cashier, StoreManager to Manager, Admin to Owner/Admin. |
| `ProgramSetting` (key/value) | Same table with `OrganizationId` in the key: one program per organization, defaults apply until an admin saves a value. |
| `Transaction` / `TransactionLine` | Loyalty transaction rows scoped by organization and location, linked to the POS sale. |
| Raffle, promotions, notifications, refund exceptions, OTP challenges | Same entities with `OrganizationId`. |
| Audit log | POS `AuditEvent`. |
| Demo mode (clock offset, reset, mock OTP screen) | Not ported. `TimeProvider` is still injected for all time logic. |

## Auth

Staff login is unchanged. Customer login uses the same `/api/v1/auth/login` with `isCustomer: true` and the
organization; customer tokens carry their own audience and the customer id.

## Layering

Loyalty services call repositories through `IUnitOfWork`, as the rest of this solution does:

- `UnifiedPOS.Domain/Loyalty`: entities, pure rules, settings snapshot, error codes (no I/O).
- `UnifiedPOS.Application`: loyalty services and DTOs, repository interfaces.
- `UnifiedPOS.Infrastructure`: EF configuration, repositories, migration.
- `UnifiedPOS.API`: controllers with the loyalty routes.
- `UnifiedPOS.BackgroundServices`: expiry, reminders, raffle periods.

## Milestones

1. **Domain** (done): rules, settings, errors, entities with `OrganizationId`; 180 rule tests ported (FsCheck property tests not yet).
2. Persistence (done): EF configurations, additive migration (`LoyaltyProgram`), organization deletion purge. Loyalty repositories on `IUnitOfWork` come with the services in 3 to 7.
3. Customer auth (done): register/login OTP, `isCustomer` login, `IOtpProvider`, customer token and policy.
4. Customer APIs (done): `/me`, wallet, activity, raffle, notifications.
5. Register APIs (done): lookup, quote, commit, void, list. Refund exception log/approve/reject come with the admin APIs in 6. Hooks into POS checkout are a later step (see open items).
6. Admin APIs (done): settings, store profiles, customers, adjustments, refund exceptions, ledger check, summary report. Raffles, promotions and jobs come with 7.
7. (done) Jobs: expiry and reminders. Then raffles (`admin/raffles`, draw), promotions (`admin/promotions`, `/promotions`) and geofence push, and the `admin/jobs/{name}/run` endpoint.

## Open items

- Decided: loyalty routes live under `/api/v1/loyalty`, and loyalty keeps its own request/response and error shape.
- Decided for now: `/loyalty/pos/transactions` commit stays a separate call, as in the loyalty app. Driving it from the
  POS checkout and refund flow is a later step.
- Real SMS and push providers (interfaces and mocks only until chosen).

## Endpoint changes (loyalty app before, unified POS after)

Request and response bodies stay as the loyalty app has them (snake_case, `{"error": {"code", "message"}}`). Only URLs
and the login call change. Staff sign-in now uses the POS login (`POST /api/v1/auth/login`) and its token.

| Before | After |
|---|---|
| `POST /api/v1/auth/register/start` | `POST /api/v1/loyalty/auth/register/start` (+ `organization_id`) |
| `POST /api/v1/auth/register/verify` | `POST /api/v1/loyalty/auth/register/verify` (+ `organization_id`) |
| `POST /api/v1/auth/login/start` | `POST /api/v1/loyalty/auth/login/start` (+ `organization_id`) |
| `POST /api/v1/auth/login/verify` | `POST /api/v1/auth/login` with `isCustomer: true`, `organizationId`, `phone`, `code` (see note below) |
| `POST /api/v1/auth/staff/login` | `POST /api/v1/auth/login` (POS login, unchanged) |
| `GET/PATCH /api/v1/me` | `/api/v1/loyalty/me` |
| `GET /api/v1/me/wallet`, `/activity`, `/raffle`, `/notifications` | `/api/v1/loyalty/me/...` |
| `POST /api/v1/me/notifications/{id}/read` | `/api/v1/loyalty/me/notifications/{id}/read` |
| `POST /api/v1/me/geofence-events` | `/api/v1/loyalty/me/geofence-events` |
| `GET /api/v1/stores`, `/promotions` | `/api/v1/loyalty/stores`, `/api/v1/loyalty/promotions` (+ `organization_id` query) |
| `GET /api/v1/pos/products` | Not ported: the register uses the POS catalog (`/api/v1/catalog`), and sale lines still carry `sku`, `description`, `category`, `qty`, `unit_price_cents` |
| `GET /api/v1/pos/customers/lookup` | `/api/v1/loyalty/pos/customers/lookup` |
| `POST /api/v1/pos/transactions/quote`, `POST /pos/transactions`, `POST /pos/transactions/{id}/void`, `GET /pos/transactions` | `/api/v1/loyalty/pos/transactions/...` (staff POS token; commits are stored with source `realtime`) |
| `GET/PUT /api/v1/admin/settings` | `/api/v1/loyalty/admin/settings` (per organization; owner/admin) |
| `GET /api/v1/admin/stores`, `GET /stores/{id}` | `/api/v1/loyalty/admin/stores...`: the organization's POS stores plus `code`, `is_pilot`, `geofence_radius_m` (`code` is null until set up) |
| `PUT /api/v1/admin/stores/{id}` | Same URL under `/loyalty/admin`, but the body is only `code`, `geofence_radius_m`, `is_pilot`. Name, address, coordinates and active are edited on the POS location |
| `POST /api/v1/admin/stores`, `DELETE /stores/{id}` | Not ported: stores are created and deactivated as POS locations |
| `/api/v1/admin/promotions` | `/api/v1/loyalty/admin/promotions` |
| `/api/v1/admin/customers`, `customers/{id}`, `customers/{id}/adjustments` | `/api/v1/loyalty/admin/...` |
| `/api/v1/admin/refund-exceptions` (+ `approve`, `reject`) | `/api/v1/loyalty/admin/...` |
| `/api/v1/admin/raffles` (+ `entries`, `draw`), `ledger/check`, `jobs/{name}/run`, `reports/summary` | `/api/v1/loyalty/admin/...` |
| `/api/v1/demo/*` | Not ported |

Reason for the prefix: `/api/v1/pos` and `/api/v1/auth` already exist in the POS API for other purposes.
Organization comes from the staff token; customer calls before sign-in send `organization_id` in the body.

### Customer login note

`POST /api/v1/auth/login` is a POS endpoint, so for `isCustomer: true` it answers in the POS envelope, not the loyalty
format: `{"success": true, "data": {"accessToken", "tokenType", "expiresAt", "customer": {...}}}` with camelCase names.
The customer token is a separate JWT (audience `Jwt:CustomerAudience`, default `UnifiedPOS.Customer`, lifetime
`Jwt:CustomerAccessMinutes`, default 60) and is accepted only by `/api/v1/loyalty/me/*`; staff tokens are refused there.
Wrong code, unknown phone and similar errors on this endpoint are POS problem details with the loyalty code in `code`
(`OTP_INVALID`, `OTP_EXPIRED`, `CUSTOMER_NOT_FOUND`, ...). Register/verify returns the same token as loyalty did
(`/api/v1/loyalty/auth/register/verify`, snake_case).

### Configuration

`Loyalty:Otp:Provider` is `Mock` (default outside Production: code `123456`, returned as `demo_code`) or `None`
(default in Production: the API starts, but sending a code fails until a real SMS provider is added). `Mock` in
Production stops the app at startup.

## Milestone 7 notes (jobs, raffles, promotions)

- Scheduled jobs run in-process via a hosted service in `UnifiedPOS.BackgroundServices`. Config: `Loyalty:Jobs:Enabled` (default true) and `Loyalty:Jobs:PollMinutes` (default 15, 1-1440).
- Schedule per organization, in `program.timezone`: 02:00 expire points, 02:30 close raffle periods, 10:00 expiry reminders. The last-run date is kept in memory, so a restart may re-run a job; the jobs are idempotent.
- `POST /api/v1/loyalty/admin/jobs/{name}/run` (owner/admin) runs one job on demand: `expire_points`, `close_raffle_periods`, `send_expiry_reminders`.
- Public reads `GET /loyalty/stores` and `GET /loyalty/promotions` take `organization_id` and need no token.
