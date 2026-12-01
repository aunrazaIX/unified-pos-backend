# Alpha API contract

All paths below start with `/api/v1/alpha`. Existing password authentication remains `/api/v1/auth/login`, `/refresh`, `/logout`. Use HTTPS and `Authorization: Bearer <accessToken>`. The existing frontend server proxy can keep tokens in HttpOnly secure cookies; never put them in browser storage. API responses use `Cache-Control: no-store, private`.

Success is HTTP 200 with `{ "success": true, "data": ..., "message": "" }`. Directory data is `{ "items": [], "totalCount": 0, "currentPage": 1, "pageSize": 25 }`. `currentPage` is 1–1,000,000, `pageSize` 1–100, `searchString` at most 100 characters. Organization/store/account/register/product directories support search. Draft history is paginated, status-separated and optionally filtered by store; no unsupported draft search is implied.

Every POST/PUT/DELETE alpha request requires `Idempotency-Key: <nonempty UUID>`. Reuse a key for retries of the same logical request/payload. A new edit requires a new key. A key reused for different payload or changed assignment/selected-store scope returns 409. Store-selection keys are additionally scoped to the server session. Persisted successful responses are snapshots, not a fresh read; fetch the record after a retried write if current state is needed. Completion additionally treats an already completed draft ID as idempotent even under a new key.

## Personas

| API role numeric value | Frontend persona | Scope |
|---|---|---|
| Owner=0, Admin=1 | org-admin | Own organization; manage its stores/store admins, inspect store operations |
| Manager=2 | store-admin | Explicitly selected, currently assigned active store |
| Cashier=3 | cashier | One permitted store, current assigned registers, own drafts/local sales |
| PlatformAdmin=4 | platform-admin | Cross-organization inspection, organization administration and organization-admin provisioning; no store operational mutations |

Enums retain existing numeric JSON encoding. JWT role claims/token response consumers must accept PlatformAdmin as well. Platform is not an Owner alias. Existing Owners are not promoted automatically. To provision an initial platform account, use the existing secure bootstrap settings with `Bootstrap:Role=PlatformAdmin`, a separately named administrative home organization, a globally unique username and password. A missing PlatformAdmin seed defaults to the requested password `Test4321#` when no Bootstrap:OwnerPassword is configured; an explicit configured password overrides the default. Other bootstrap roles require an explicitly configured password. Existing accounts with a different role cause bootstrap to stop; bootstrap never changes their role/password. Disable bootstrap after initial provisioning. Bootstrap uses the shared 9–128 character creation policy in all environments. The legacy AllowDevelopmentShortPassword flag no longer changes validation; production still requires explicit AllowProduction opt-in.

## Endpoints

| Method/path | Request | Result / authorization |
|---|---|---|
| GET `/organizations/{org}/inspection/{kind}` | optional id, pagination | Platform-only legacy record/relationship inspection; kinds: categories, stock, customers, shifts, carts, sales, refunds, day-closes, audits, operations, outbox. Sales/carts/refunds include safe line relationships; operation hashes/responses and outbox payloads are never returned. |
| GET `/context` | — | Current safe account identity, assigned store/register IDs, selectedStoreId; any authenticated persona |
| POST `/selected-store` | `{storeId}` | `{selectedStoreId}`; assigned Manager only, server session context |
| GET `/organizations` | pagination/search | Organization directory; Platform all, organization admins own |
| POST `/organizations` | OrganizationInput | OrganizationView; Platform only |
| PUT `/organizations/{id}` | OrganizationInput | OrganizationView; Platform only; currency changes rejected |
| GET `/organizations/{org}/stores` | pagination/search | StoreView directory; Platform/org admins scoped, Manager/Cashier assigned |
| POST `/organizations/{org}/stores` | LocationRequest | StoreView; own organization admin only |
| PUT `/organizations/{org}/stores/{id}` | LocationRequest | StoreView; own organization admin only |
| GET `/records/{kind}/{id}` | kind=organization/store/register/user | Safe detail projection, subject to persona scope; no raw entities/credential material |
| DELETE `/records/{kind}/{id}` | kind=organization/store/register/user | null; Platform organizations/org-admin accounts, org admin stores/store-admin accounts, selected-store Manager registers/cashiers; business dependencies block account deletion; unused-account deletion explicitly removes assignments/sessions; other records block on dependencies |
| GET `/organizations/{org}/stores/{store}/registers` | pagination/search | RegisterView directory; cashier sees assigned registers only |
| POST `/stores/{store}/registers` | `{name,isActive}` | RegisterView; selected-store Manager only |
| PUT `/stores/{store}/registers/{id}` | `{name,isActive}` | RegisterView; selected-store Manager only |
| GET `/organizations/{org}/accounts` | optional storeId, pagination/search | AccountView directory with assignment IDs; Platform/org admin scoped, Manager sees selected-store cashiers; cashier uses own context/detail |
| POST `/organizations/{org}/accounts` | AccountInput | AccountView; Platform creates Admin; org admin creates Manager; selected-store Manager creates Cashier |
| PUT `/accounts/{id}/assignments` | AssignmentInput | AccountView; same role boundaries; replacement is atomic and revokes sessions |
| PUT `/stores/{store}/registers/{register}/cashiers` | `{cashierIds: UUID[]}` | `{registerId,cashierIds}`; selected-store Manager only; atomically replaces this register's cashiers without removing their other registers |
| GET `/organizations/{org}/products` | required status=pending/synced, optional storeId, pagination/search | ProductView directory. Omitting storeId returns shared organization catalog; storeId filters origin |
| GET `/products/{id}` | — | ProductView; scoped shared catalog |
| POST `/products` | ProductInput | ProductView always pending; selected-store Manager or cashier quick-add with assigned registerId and barcode |
| DELETE `/products/{id}` | — | null; originating selected-store Manager, Pending only, dependencies block |
| GET `/registers/{register}/lookup/{code}` | SKU or barcode, max 64 | ProductView or 404/409; assigned cashier register only; does not write any draft |
| GET `/organizations/{org}/drafts` | optional storeId, pagination | DraftView directory, unfinished and undeleted only |
| GET `/organizations/{org}/completed-sales` | optional storeId, pagination | DraftView directory, completed only |
| GET `/organizations/{org}/activity` | optional storeId | ActivityView[] grouped by currency and completed boolean |
| GET `/drafts/{id}` | — | DraftView; inspect or resume; no state transition |
| POST `/drafts/{id}/quote` | QuoteInput | QuoteView; owning cashier/register; persisted 15-minute preview, no draft creation or completion |
| PUT `/drafts/{id}` | DraftInput | DraftView; create with expectedRevision=0 or autosave matching revision; owning cashier/register only |
| POST `/drafts/{id}/complete` | RevisionInput | DraftView; owning cashier/current assigned register; sole completion transition |
| DELETE `/drafts/{id}` | RevisionInput in JSON body | null; owner cashier or selected-store Manager; stale/completed records rejected, tombstone retained |

Platform and organization-admin detail/list/summary scope is the same. A store administrator must select an assigned active store even when inspecting shared products; the origin of a product does not limit organization-wide visibility. A cashier's removed register assignment removes access to that register's history and operations immediately. Assignment-removal requests revoke sessions, requiring login again. Multiple concurrent cashiers can be assigned to one register; alpha checkout does not open an exclusive legacy shift.

## Schemas and examples

Live OpenAPI is `/openapi/v1.json` (development UI `/swagger`). Alpha request DTOs are `Application/DTOs/AlphaDTO.cs`; store input is `OrganizationDTO.LocationRequest`. Product/draft/activity responses have explicit OpenAPI response schemas. Error responses are ProblemDetails.

Authentication:

```json
{"userName":"cashier.username","password":"<supplied securely>"}
```

Login/refresh data contains accessToken, refreshToken, expiresOn, userId, organizationId, role and optional registerId. These session credentials are returned only by authentication, never account/catalog/list/detail endpoints. Refresh rotates its secret while retaining the original session expiry; logout revokes that session. Access-token expiry and server session expiry are both enforced.

OrganizationInput/View: `{id?,name,currency}`; currency is an uppercase three-letter code. AccountInput:

```json
{"name":"Alex","userName":"alex.cashier","password":"<9–128 characters supplied securely>","role":3,"storeIds":["11111111-1111-1111-1111-111111111111"],"registerIds":["22222222-2222-2222-2222-222222222222"]}
```

`name` is optional, at most 100; blank display names fall back to username. Username is globally unique and 3–100 characters. AccountView contains `id,name,userName,role,isActive,storeIds,registerIds`, never passwords/hashes. AssignmentInput contains only `storeIds,registerIds`, each at most 100 unique IDs. Managers can have many stores and no register assignments; cashier creation requires one store, and all registers must belong to it. Organization-admin account assignments are empty. A fully unassigned cashier is disabled by scope checks until reassigned; org admins cannot mutate cashier assignments. Register-side replacement accepts at most 100 selected IDs; interactive existing membership/session limits are 1,000/10,000 and return conflict rather than partially applying oversized changes.

Store input:

```json
{"name":"Central","address":"12 Main Road","city":"Karachi","region":"Sindh","postalCode":"74000","country":"Pakistan","timeZoneId":"Asia/Karachi","hours":"09:00–18:00","taxSettingsNotes":"Awaiting approved tax configuration","receiptSettingsNotes":"Awaiting receipt integration","isActive":true}
```

`name` max 100; address required max 300; timeZoneId valid and max 100; city/region/country max 100, postalCode max 30, hours max 1000, setup notes max 500. StoreView returns those fields plus id/organizationId. Setup notes are inert metadata. Structured alpha tax settings are described below. Alpha still rejects attempts to alter legacy taxRate/receiptHeader; those retain their existing explicit API contracts. Set isActive explicitly for new stores. RegisterView is `{id,storeId,name,isActive}`.

ProductInput:

```json
{"storeId":"11111111-1111-1111-1111-111111111111","registerId":"22222222-2222-2222-2222-222222222222","name":"Coffee Beans","sku":"COFFEE-001","barcode":"1234567890123","category":"Groceries","description":"Whole beans","confirmedSimilarIds":[]}
```

registerId is required for cashier quick-add, omitted for Manager creation. name max 160, SKU/barcode max 64, category required max 100, description max 1000. Codes are trimmed/uppercased. Category text reuses or atomically creates organization category metadata. ProductView is `{id,organizationId,storeId,name,sku,barcode,category,description,syncStatus,createdAt}`. New products have no authoritative price, stock or tax contract through this endpoint. `storeId` may be null only for legacy products lacking provenance. A normalized exact duplicate returns 409 and cannot be confirmed away. Similar-name 409 includes `similarProducts: {items:[{id,name,sku}],totalCount,currentPage,pageSize}`; show candidates and resubmit reviewed IDs in confirmedSimilarIds. If totalCount exceeds the 100 candidate bound, refine the name rather than bulk-confirming a large conflict set. No endpoint marks synchronized. Existing `/catalog/products/{id}/review` is manager metadata review and does not change `syncStatus`.

Backward-compatible create/autosave example for an untouched tax-Off store at `/drafts/33333333-3333-3333-3333-333333333333` (configured stores use the quote flow below):

```json
{"registerId":"22222222-2222-2222-2222-222222222222","currency":"PKR","expectedRevision":0,"lines":[{"productId":"44444444-4444-4444-4444-444444444444","quantity":2,"unitPriceCents":125}],"plannedCashCents":200,"plannedCardCents":50}
```

The server derives organization, store, cashier and name/SKU snapshots. A cart has 1–100 distinct available general-retail products, quantity 1–999 per line. Only PKR/USD/EUR/GBP/AED/CAD/AUD are accepted; all use two minor digits in this contract. Each amount and the server-calculated total must be 0–10,000,000,000 minor units. No client total is accepted as authority. Cash+card allocations must equal the estimate. There are no card number, expiry, CVV, PIN or payment-provider fields.

DraftView:

```json
{"id":"33333333-3333-3333-3333-333333333333","organizationId":"55555555-5555-5555-5555-555555555555","storeId":"11111111-1111-1111-1111-111111111111","registerId":"22222222-2222-2222-2222-222222222222","cashierId":"66666666-6666-6666-6666-666666666666","cashierName":"Alex","registerName":"Register 1","currency":"PKR","status":"draft","paymentStatus":"not-processed","calculationBasis":"local-entered-price-estimate","revision":1,"subtotalCents":250,"taxAmountCents":0,"taxEnabled":false,"taxRateBasisPoints":0,"taxMode":0,"appliedTaxConfigurationRevision":0,"totalCents":250,"plannedCashCents":200,"plannedCardCents":50,"createdAt":"2026-11-30T10:00:00Z","updatedAt":"2026-11-30T10:00:00Z","completedAt":null,"lines":[{"productId":"44444444-4444-4444-4444-444444444444","name":"Coffee Beans","sku":"COFFEE-001","quantity":2,"unitPriceCents":125}]}
```

Complete or delete with `{ "expectedRevision": 1 }`. Autosave with that revision returns 2. Completion increments revision, sets completedAt and status=completed, keeps paymentStatus=not-processed. Completion does not accept replacement lines or prices: flush autosave, await success, then complete that returned revision. Never turn a generic save into completion. Do not sum different currencies. ActivityView is `{currency,completed,count,quantity,amountCents}`; an empty scope returns `[]`.

## Errors

400 = invalid JSON/model/quantities/allocations/pagination/idempotency key; 401 = missing/expired/revoked/invalid session; 403 = role, assignment, selection or owner mismatch; 404 = absent record/barcode; 409 = duplicate/dependency/stale revision/completed immutability/reused operation key; 429 = rate limit. Unexpected failures return sanitized 500. Validation uses ValidationProblemDetails with field errors; domain conflicts use ProblemDetails with detail/traceId and optional similarProducts.

On 409 stale revision, fetch the latest record and let the operator reconcile. Never blindly autosave the stale cart under the new revision. On 401 discard server-session cookies through the existing frontend auth flow; on 403 refresh authorized context. Do not reinterpret local completion as successful gateway authorization, settlement or receipt issuance.


## Store taxation and server quotes

This applies to alpha checkout only. Legacy carts, sales, payments, refunds and
`Location.TaxRate` retain their existing behavior. TaxSettingsNotes remains inert.
These are administrator-supplied configurations, not jurisdictional or fiscal rules.

Store POST/PUT inputs accept this group (all three together, or omit all three):

```json
{"name":"Central","address":"12 Main Road","timeZoneId":"Asia/Karachi","isActive":true,"taxEnabled":true,"taxRateBasisPoints":1800,"taxMode":0}
```

- `taxEnabled`: boolean. New and migrated stores default Off.
- `taxRateBasisPoints`: integer 0–10000 (0–100%, a technical contract bound).
  `1800` means 18%; `125` means 1.25%; zero is valid even when enabled.
  Fractions of a basis point, negative rates and values above 10000 are rejected.
- `taxMode`: numeric enum, `0` = Exclusive, `1` = Inclusive. Other values and
  fractional numbers are rejected. New/migrated stores default Exclusive.
- Omitting the whole group on PUT preserves existing settings, so older clients
  cannot silently turn off taxation. Supplying only part of the group is 400.
- StoreView (list and detail) returns all three plus `taxConfigurationRevision`.
  Only tax configuration changes increment that revision; descriptive edits do not.
- Owner/Admin may configure stores only in their own organization. PlatformAdmin
  can inspect; Manager/Cashier cannot configure taxes. Existing assignment and
  selected-store enforcement remains unchanged.

### Quote → review → allocate → save → explicit complete

1. Generate a draft UUID. POST `/drafts/{id}/quote` with `QuoteInput` and an
   Idempotency-Key. For new drafts use expectedRevision=0; for an open draft use
   the latest revision returned by GET/save. This does not create/save a draft.

```json
{"registerId":"22222222-2222-2222-2222-222222222222","currency":"PKR","expectedRevision":0,"lines":[{"productId":"44444444-4444-4444-4444-444444444444","quantity":2,"unitPriceCents":125}]}
```

Example `data` for Exclusive 18% (IDs illustrative; expiry is server-generated):

```json
{"quoteId":"55555555-5555-5555-5555-555555555555","draftId":"33333333-3333-3333-3333-333333333333","registerId":"22222222-2222-2222-2222-222222222222","storeId":"11111111-1111-1111-1111-111111111111","currency":"PKR","expectedRevision":0,"expiresAt":"2026-12-02T12:15:00Z","subtotalCents":250,"taxAmountCents":45,"totalCents":295,"taxEnabled":true,"taxRateBasisPoints":1800,"taxMode":0,"taxConfigurationRevision":1}
```

2. Display the returned subtotal, tax, total, mode, rate and enabled state. Let
   the cashier review and allocate the **returned total**, not a frontend tax
   calculation. PUT `/drafts/{id}` with the same quote inputs plus `quoteId` and
   allocations; use a new Idempotency-Key for this save:

```json
{"quoteId":"55555555-5555-5555-5555-555555555555","registerId":"22222222-2222-2222-2222-222222222222","currency":"PKR","expectedRevision":0,"lines":[{"productId":"44444444-4444-4444-4444-444444444444","quantity":2,"unitPriceCents":125}],"plannedCashCents":200,"plannedCardCents":95}
```

3. Save returns DraftView and the next revision. Details, both history directories
   and completion return persisted `subtotalCents,taxAmountCents,totalCents,
   taxEnabled,taxRateBasisPoints,taxMode,appliedTaxConfigurationRevision` alongside
   existing fields. `subtotalCents` always excludes tax. Stored line prices remain
   the entered prices: net in Exclusive mode, gross in Inclusive mode.
4. Flush pending saves, then explicitly POST `/drafts/{id}/complete` with the saved
   `expectedRevision`. No quote, save, lookup or read performs completion.

Quotes expire after 15 minutes and are bound to cashier, actual register/store,
draft ID, expected revision, currency, product IDs, quantities, entered prices,
and store tax configuration/revision. They cannot be transferred to another
checkout. Product availability and scope are revalidated at save. Ignore any
client tax amounts/settings/store claims: the server derives its store through
the authorized active register. Quotes are persisted as immutable short-lived
fingerprints; the idempotency response preserves the preview snapshot. An expiry
index supports future retention cleanup; no automatic purge policy is introduced.

Tax configuration changes (including changing back to old values) invalidate old
quotes. Completion returns **409** when the open draft's applied configuration
revision differs from the store's current revision. Fetch current draft, get a
new quote with a **new key**, show changes for user review, update allocation,
then save with its quoteId and complete the returned revision. Completion never
recalculates or silently overwrites the saved breakdown. A saved reviewed quote
may expire before completion without invalidating its persisted draft snapshot;
configuration/revision checks still apply. Completed sales are immutable and
retries return their original tax snapshot even if settings later change.

Same-key retries return the original response, including an expired quote or an
older save snapshot. Obtain a new quote with a new key when expired or changed;
never reuse a key with changed inputs. Completion retains its draft-ID duplicate
completion guard. Distinct drafts and currency groups remain separate.

### Arithmetic and limits

All monetary values are integer minor units (`Cents` naming is retained). Checked
integer operations are used throughout. Sum `quantity * unitPriceCents` across
all lines first; round tax **once per cart**, nearest minor unit, exact half up:

- Off: subtotal = entered sum, tax = 0, total = entered sum, applied rate = 0.
- Exclusive: tax = roundHalfUp(entered sum × rate / 10000), subtotal = entered
  sum, total = subtotal + tax.
- Inclusive: tax = roundHalfUp(entered sum × rate / (10000 + rate)), total =
  entered sum, subtotal = total − tax.

For an entered sum of 250 at 18% Inclusive: subtotal=212, tax=38, total=250.
No per-line tax rounding, currency conversions or product/jurisdiction exemptions
are implied. Existing limits remain: 1–100 distinct general-retail products,
quantity 1–999, nonnegative unit prices up to 10,000,000,000; both entered sum and
final total must be at most 10,000,000,000. Cash/card allocations are nonnegative,
bounded, and must sum exactly to server total. Supported currencies remain PKR,
USD, EUR, GBP, AED, CAD, AUD; reports never combine currencies.

### Errors and rollout

- 400: invalid rate/mode/precision, partial settings group, input/bounds violation,
  unavailable product, or allocation not equal to calculated total.
- 401: expired/revoked session. 403: role, organization, selected-store,
  cashier or register scope violation. 404: missing scoped records.
- 409: stale draft revision, missing/expired/mismatched quote, changed tax
  configuration, deleted/completed draft, or idempotency conflict. Surface the
  ProblemDetails `detail` and retain unsaved inputs for explicit reconciliation.

Deploy migration `20261201194257_AlphaStoreTax` **before deploying this backend**.
It adds store settings, draft tax snapshots, CheckoutQuote, and SQL constraints.
It backfills all existing open/completed/deleted drafts as tax Off, zero tax,
subtotal equal to the original total, preserving totals/currency/revision/times.
Existing stores are Off even if legacy TaxRate or notes contain a rate. No legacy
sale financial fields are rewritten. Review/apply `AlphaStoreTax.sql` through the
normal deployment process; do not reset a database. The incremental SQL script
requires the database to already include `20261130105259_AlphaAccountAndStoreMetadata`.
For a new database, apply the full EF migration chain instead. With the target
`ConnectionStrings__POSConnection` injected by deployment secret management:

```sh
dotnet ef database update --project UnifiedPOS.Infrastructure --startup-project UnifiedPOS.Infrastructure
```

The infrastructure design-time factory reads that environment key; it does not
load API user secrets. Run migrations as a deployment step, not from cashier
requests. Then deploy/restart the API and verify `/health` and the OpenAPI schema.
Downgrade refuses to discard
configured tax or quote history; use a forward migration.

Frontend compatibility: response fields are additive. Untouched Off stores
(taxConfigurationRevision=0) still accept old saves without quoteId. Once store
settings are configured/changed, updated clients must quote before saving, even
if taxation is later Off. Update frontend types, proxy allowlist, totals display,
autosave sequencing, review handling and allocation logic **before enabling
store taxation**. Pre-upgrade idempotency responses may omit additive fields;
GET the draft for its migrated snapshot. Existing JSON enum encoding stays numeric.
No gateway payments, offline replay, inventory mutations or fiscal receipt claims
are added. `paymentStatus=not-processed` and calculationBasis remain unchanged.
