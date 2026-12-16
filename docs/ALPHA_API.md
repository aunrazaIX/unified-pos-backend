# Alpha API contract

PlatformAdmin organization deletion (`DELETE /api/v1/alpha/records/organization/{id}`) permanently removes the organization and all its tenant records, including completed sales/checkouts, refunds, stock, users, sessions, assignments, store image files, audits, operations, and outbox messages. The cleanup is atomic and supports idempotent retries. Organizations containing PlatformAdmin accounts return 409. A deletion audit is retained in the acting platform administrator’s organization. Store/register/user/product deletion dependency restrictions remain unchanged.


All paths below start with `/api/v1/alpha`. Existing password authentication remains `/api/v1/auth/login`, `/refresh`, `/logout`. Use HTTPS and `Authorization: Bearer <accessToken>`. The existing frontend server proxy can keep tokens in HttpOnly secure cookies; never put them in browser storage. API responses use `Cache-Control: no-store, private`.

Success is HTTP 200 with `{ "success": true, "data": ..., "message": "" }`. Directory data is `{ "items": [], "totalCount": 0, "currentPage": 1, "pageSize": 25 }`. `currentPage` is 1–1,000,000, `pageSize` 1–100, `searchString` at most 100 characters. Organization/store/account/register/product directories support search. Draft history is paginated, status-separated and optionally filtered by store; no unsupported draft search is implied.

Every POST/PUT/DELETE alpha request requires `Idempotency-Key: <nonempty UUID>`. Reuse a key for retries of the same logical request/payload. A new edit requires a new key. A key reused for different payload or changed assignment/selected-store scope returns 409. Store-selection keys are additionally scoped to the server session. Persisted successful responses are snapshots, not a fresh read; fetch the record after a retried write if current state is needed. Completion additionally treats an already completed draft ID as idempotent even under a new key.

## Personas

| API role numeric value | Frontend persona | Scope |
|---|---|---|
| Owner=0, Admin=1 | org-admin | Own organization; manage stores, registers, Managers/Cashiers, assignments and catalog/review records |
| Manager=2 | store-admin | Explicitly selected, currently assigned active store |
| Cashier=3 | cashier | One permitted store, current assigned registers, own drafts/local sales |
| PlatformAdmin=4 | platform-admin | Cross-organization administrative/catalog management and inspection; no cashier, inventory or financial mutations |

Enums retain existing numeric JSON encoding. JWT role claims/token response consumers must accept PlatformAdmin as well. Platform is not an Owner alias. Existing Owners are not promoted automatically. To provision an initial platform account, use the existing secure bootstrap settings with `Bootstrap:Role=PlatformAdmin`, a separately named administrative home organization, a globally unique username and password. A missing PlatformAdmin seed defaults to the requested password `Test4321#` when no Bootstrap:OwnerPassword is configured; an explicit configured password overrides the default. Other bootstrap roles require an explicitly configured password. Existing accounts with a different role cause bootstrap to stop; bootstrap never changes their role/password. Disable bootstrap after initial provisioning. Bootstrap uses the shared 9–128 character creation policy in all environments. The legacy AllowDevelopmentShortPassword flag no longer changes validation; production still requires explicit AllowProduction opt-in.

## Endpoints

| Method/path | Request | Result / authorization |
|---|---|---|
| GET `/organizations/{org}/inspection/{kind}` | optional id, pagination | Platform-only legacy record/relationship inspection; kinds: categories, stock, customers, shifts, carts, sales, refunds, day-closes, audits, operations, outbox. Sales/carts/refunds include safe line relationships; operation hashes/responses and outbox payloads are never returned. |
| GET `/context` | — | Current safe account identity, assigned store/register IDs, selectedStoreId; any authenticated persona |
| POST `/selected-store` | `{storeId}` | `{selectedStoreId}`; assigned Manager only, server session context |
| GET `/organizations` | pagination/search | Organization directory; Platform all, organization admins own |
| POST `/organizations` | OrganizationInput | OrganizationView; Platform only |
| PUT `/organizations/{id}` | OrganizationInput | OrganizationView; Platform any target or Owner/Admin own organization; currency changes rejected |
| GET `/organizations/{org}/stores` | pagination/search | StoreView directory; Platform/org admins scoped, Manager/Cashier assigned |
| POST `/organizations/{org}/stores` | LocationRequest | StoreView; Platform any target organization or own organization admin |
| PUT `/organizations/{org}/stores/{id}` | LocationRequest | StoreView; Platform any target organization or own organization admin |
| GET `/records/{kind}/{id}` | kind=organization/store/register/user | Safe detail projection, subject to persona scope; no raw entities/credential material |
| DELETE `/records/{kind}/{id}` | kind=organization/store/register/user | null; Platform organizations/stores/registers/tenant accounts (roles 0–3), org admin own stores/registers/Manager and Cashier accounts, selected-store Manager registers/cashiers; business dependencies block account deletion; unused-account deletion explicitly removes assignments/sessions; other records block on dependencies |
| GET `/organizations/{org}/stores/{store}/registers` | pagination/search | RegisterView directory; cashier sees assigned registers only |
| POST `/stores/{store}/registers` | `{name,isActive}` | RegisterView; Platform target store, own-organization Owner/Admin or selected-store Manager |
| PUT `/stores/{store}/registers/{id}` | `{name,isActive}` | RegisterView; Platform target store, own-organization Owner/Admin or selected-store Manager |
| GET `/organizations/{org}/accounts` | optional storeId, pagination/search | AccountView directory with assignment IDs; Platform/org admin scoped, Manager sees selected-store cashiers; cashier uses own context/detail |
| POST `/organizations/{org}/accounts` | AccountInput | AccountView; Platform creates Owner/Admin/Manager/Cashier (roles 0–3); org admin creates Manager/Cashier; selected-store Manager creates Cashier |
| PUT `/accounts/{id}/assignments` | AssignmentInput | AccountView; same role boundaries; replacement is atomic and revokes sessions |
| PUT `/stores/{store}/registers/{register}/cashiers` | `{cashierIds: UUID[]}` | `{registerId,cashierIds}`; Platform target store, own-organization Owner/Admin or selected-store Manager; atomically replaces this register's cashiers without removing their other registers |
| GET `/organizations/{org}/discounts` | pagination/search | Platform-only configuration directory, all states; executable=false |
| POST `/organizations/{org}/discounts` | ConfigurationInput | Platform-only; typed benefit, Draft revision 1; no discount application |
| GET `/organizations/{org}/discounts/{id}` | — | Platform-only DiscountView with lifecycle, current readiness/blockers and global policy revision |
| PUT `/organizations/{org}/discounts/{id}` | `{expectedRevision,configuration}` | Platform-only full replacement; omitted optional rules clear; next revision, Draft |
| POST `/organizations/{org}/discounts/{id}/lifecycle` | `{expectedRevision,state}` | Platform-only draft/configured/paused/archived; none enables execution |
| GET `/organizations/{org}/discounts/{id}/versions` | pagination, no search | Platform-only immutable snapshots, descending revision |
| GET `/organizations/{org}/discount-product-exclusions` | — | Platform-only independent global policy; revision 0/empty before first save |
| PUT `/organizations/{org}/discount-product-exclusions` | `{expectedRevision,productIds}` | Platform-only full replacement, separate revision/idempotency/history |
| GET `/organizations/{org}/discount-product-exclusions/versions` | pagination, no search | Platform-only global exclusion history |
| GET `/organizations/{org}/categories` | pagination/search | CategoryView directory `{id,name}`, including unused categories; shared catalog read authorization; see Organization category dropdown |
| GET `/organizations/{org}/products` | required status=pending/synced, optional storeId, pagination/search | ProductView directory. Omitting storeId returns shared organization catalog; storeId filters origin |
| GET `/products/{id}` | — | ProductView; scoped shared catalog |
| POST `/products` | ProductInput | ProductView always pending; Platform/Owner/Admin with target storeId, selected-store Manager, or cashier quick-add with assigned registerId and barcode |
| DELETE `/products/{id}` | — | null; Platform target product, Owner/Admin own organization or originating selected-store Manager, Pending only, dependencies block |
| PUT `/products/{id}` | ProductUpdateInput | ProductView with new revision; see Product pricing and editing |
| GET `/stores/{store}/products/{id}/price` | — | StoreProductPriceView; every persona scoped to the store |
| PUT `/stores/{store}/products/{id}/price` | `{expectedRevision,priceCents,currency}` | StoreProductPriceView; Platform/Owner/Admin/selected-store Manager |
| GET `/registers/{register}/lookup/{code}` | SKU or barcode, max 64 | ProductView or 404/409; assigned cashier register only; does not write any draft |
| GET `/organizations/{org}/drafts` | optional storeId, pagination | DraftView directory, unfinished and undeleted only |
| GET `/organizations/{org}/completed-sales` | optional storeId, pagination | DraftView directory, completed only |
| GET `/organizations/{org}/activity` | optional storeId | ActivityView[] grouped by currency and completed boolean |
| GET `/drafts/{id}` | — | DraftView; inspect or resume; no state transition |
| POST `/drafts/{id}/quote` | QuoteInput | QuoteView; owning cashier/register; persisted 15-minute preview, no draft creation or completion |
| PUT `/drafts/{id}` | DraftInput | DraftView; create with expectedRevision=0 or autosave matching revision; owning cashier/register only |
| POST `/drafts/{id}/complete` | `{expectedRevision,tenders?}` | DraftView; owning cashier/current assigned register; sole completion transition; optional tender recording (see Tender recording at completion) |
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

`name` is optional, at most 100; blank display names fall back to username. Username is globally unique and 3–100 characters. AccountView contains `id,name,userName,role,isActive,storeIds,registerIds`, never passwords/hashes. AssignmentInput contains only `storeIds,registerIds`, each at most 100 unique IDs. Managers can have many stores and no register assignments; cashier creation requires one store, and all registers must belong to it. Organization-admin account assignments are empty. Cashier replacement requires exactly one active store (zero stores is 400); historical unassigned accounts remain inaccessible until reassigned. Owner/Admin can replace own-organization Manager/Cashier assignments; Platform can manage assignments for roles 0–3 across organizations. Register-side replacement accepts at most 100 selected IDs; interactive existing membership/session limits are 1,000/10,000 and return conflict rather than partially applying oversized changes.

Store input:

```json
{"name":"Central","address":"12 Main Road","city":"Karachi","region":"Sindh","postalCode":"74000","country":"Pakistan","timeZoneId":"Asia/Karachi","hours":"09:00–18:00","taxSettingsNotes":"Awaiting approved tax configuration","receiptSettingsNotes":"Awaiting receipt integration","isActive":true}
```

`name` max 100; address required max 300; timeZoneId valid and max 100; city/region/country max 100, postalCode max 30, hours max 1000, setup notes max 500. StoreView returns those fields plus id/organizationId. Setup notes are inert metadata. Structured alpha tax settings are described below. Alpha still rejects attempts to alter legacy taxRate/receiptHeader; those retain their existing explicit API contracts. Set isActive explicitly for new stores. RegisterView is `{id,storeId,name,isActive}`.

ProductInput:

```json
{"storeId":"11111111-1111-1111-1111-111111111111","registerId":"22222222-2222-2222-2222-222222222222","name":"Coffee Beans","sku":"COFFEE-001","barcode":"1234567890123","category":"Groceries","description":"Whole beans","confirmedSimilarIds":[]}
```

registerId is required for cashier quick-add and may be omitted for administrative creation. Any supplied registerId must belong to the target store. name max 160, SKU/barcode max 64, category required max 100, description max 1000. Codes are trimmed/uppercased. Category text reuses or atomically creates organization category metadata. ProductView is `{id,organizationId,storeId,name,sku,barcode,category,description,syncStatus,createdAt,reviewStatus,priceCents,currency,revision,isActive,storePriceCents}`. New products are created unpriced (`priceCents: null`); set the price with PUT `/products/{id}`. Stock and tax are not part of this endpoint. `storeId` may be null only for legacy products lacking provenance. A normalized exact duplicate returns 409 and cannot be confirmed away. Similar-name 409 includes `similarProducts: {items:[{id,name,sku}],totalCount,currentPage,pageSize}`; show candidates and resubmit reviewed IDs in confirmedSimilarIds. If totalCount exceeds the 100 candidate bound, refine the name rather than bulk-confirming a large conflict set. No endpoint marks synchronized. Existing `/catalog/products/{id}/review` is manager metadata review and does not change `syncStatus`.

Create/autosave example (explicit price equal to the server price; omit `unitPriceCents` to use the server price) for an untouched tax-Off store at `/drafts/33333333-3333-3333-3333-333333333333` (configured stores use the quote flow below):

```json
{"registerId":"22222222-2222-2222-2222-222222222222","currency":"PKR","expectedRevision":0,"lines":[{"productId":"44444444-4444-4444-4444-444444444444","quantity":2,"unitPriceCents":125}],"plannedCashCents":200,"plannedCardCents":50}
```

The server derives organization, store, cashier and name/SKU snapshots. A cart has 1–100 distinct available general-retail products, quantity 1–999 per line. Only PKR/USD/EUR/GBP/AED/CAD/AUD are accepted; all use two minor digits in this contract. Each amount and the server-calculated total must be 0–10,000,000,000 minor units. No client total is accepted as authority. Cash+card allocations must equal the estimate. There are no card number, expiry, CVV, PIN or payment-provider fields.

DraftView:

```json
{"id":"33333333-3333-3333-3333-333333333333","organizationId":"55555555-5555-5555-5555-555555555555","storeId":"11111111-1111-1111-1111-111111111111","registerId":"22222222-2222-2222-2222-222222222222","cashierId":"66666666-6666-6666-6666-666666666666","cashierName":"Alex","registerName":"Register 1","currency":"PKR","status":"draft","paymentStatus":"not-processed","calculationBasis":"server-catalog-price","revision":1,"subtotalCents":250,"taxAmountCents":0,"taxEnabled":false,"taxRateBasisPoints":0,"taxMode":0,"appliedTaxConfigurationRevision":0,"totalCents":250,"plannedCashCents":200,"plannedCardCents":50,"createdAt":"2026-11-30T10:00:00Z","updatedAt":"2026-11-30T10:00:00Z","completedAt":null,"lines":[{"productId":"44444444-4444-4444-4444-444444444444","name":"Coffee Beans","sku":"COFFEE-001","quantity":2,"unitPriceCents":125,"priceSource":"catalog","serverPriceCents":125,"priceOverrideReason":null}]}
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
  can configure taxes across organizations; Manager/Cashier cannot configure taxes. Existing assignment and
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

## Store location media and Google Maps

All routes below use the `/api/v1/alpha` prefix, bearer authentication, the
existing live session checks and private/no-store response headers. Every write
requires `Idempotency-Key: <nonempty UUID>`. Existing JSON store clients remain
compatible. Existing stores have `googleMapsUrl: null` and `locationImages: []`.

| Method / path | Body | Result |
|---|---|---|
| POST `/organizations/{org}/stores` | Existing LocationRequest JSON, optional `googleMapsUrl` | StoreView |
| PUT `/organizations/{org}/stores/{store}` | Existing LocationRequest JSON, optional `googleMapsUrl` | StoreView |
| PUT `/organizations/{org}/stores/{store}/google-maps` | `{ "googleMapsUrl": "https://maps.app.goo.gl/AbC123" }` | StoreView |
| POST `/organizations/{org}/stores/{store}/location-images` | multipart/form-data; repeat field `files`, 1–8 files | Array of newly added StoreImageView values, in submitted order |
| DELETE `/organizations/{org}/stores/{store}/location-images/{image}` | No body | null |
| GET `/stores/{store}/location-images/{image}` | No body | Binary JPEG/PNG, not a JSON envelope |
| GET `/organizations/{org}/stores` | Existing pagination/search | StoreView directory, including media metadata |
| GET `/records/store/{store}` | No body | StoreView, including media metadata |

The success envelope is unchanged: HTTP 200, `{ "success": true, "data": ...,
"message": "" }`. The binary GET returns the stored MIME type, a generated
attachment filename, and `X-Content-Type-Options: nosniff`.

Create example (`Content-Type: application/json`):

```json
{
  "name": "Central",
  "address": "12 Main Road",
  "timeZoneId": "Asia/Karachi",
  "isActive": true,
  "googleMapsUrl": "https://www.google.com/maps?q=Karachi"
}
```

The store PUT uses the same complete LocationRequest shape as before. Omitting
`googleMapsUrl` or sending null on that existing endpoint preserves the saved
link; sending an empty string clears it. The focused `google-maps` PUT changes
only the link; null, empty string or an omitted property on that endpoint clears
it. Invalid links leave existing store data unchanged.

Multipart example (let the HTTP client generate the multipart boundary):

```sh
curl -X POST "$BASE/api/v1/alpha/organizations/$ORG/stores/$STORE/location-images" \
  -H "Authorization: Bearer $TOKEN" \
  -H "Idempotency-Key: $UPLOAD_KEY" \
  -F 'files=@/local/front.jpg;type=image/jpeg' \
  -F 'files=@/local/interior.png;type=image/png'
```

Focused link update and deletion examples:

```sh
curl -X PUT "$BASE/api/v1/alpha/organizations/$ORG/stores/$STORE/google-maps" \
  -H "Authorization: Bearer $TOKEN" -H "Idempotency-Key: $MAPS_KEY" \
  -H 'Content-Type: application/json' \
  --data '{"googleMapsUrl":"https://maps.app.goo.gl/AbC123"}'
curl -X DELETE "$BASE/api/v1/alpha/organizations/$ORG/stores/$STORE/location-images/$IMAGE" \
  -H "Authorization: Bearer $TOKEN" -H "Idempotency-Key: $DELETE_KEY"
```

StoreView adds `googleMapsUrl: string | null` and `locationImages:
StoreImageView[]`. Each image has exactly this metadata shape; no bytes, base64,
client filename, filesystem path or storage credentials are returned:

```json
{
  "id": "11111111-1111-1111-1111-111111111111",
  "displayOrder": 0,
  "fileName": "11111111111111111111111111111111.jpg",
  "contentType": "image/jpeg",
  "sizeBytes": 125000,
  "width": 1200,
  "height": 800,
  "createdAt": "2026-12-02T12:00:00Z",
  "url": "/api/v1/alpha/stores/22222222-2222-2222-2222-222222222222/location-images/11111111-1111-1111-1111-111111111111"
}
```

IDs are stable UUIDs; filenames are generated from those IDs and the decoded
format. `sizeBytes` describes the sanitized stored file, which may differ from
the input. Images are listed by `displayOrder`, an assigned slot 0–7. Deleting
one image preserves the IDs and orders of the others; subsequent uploads fill
available slots in ascending order. There is no image reorder endpoint.

### Creation sequence and retries

1. Create the store with JSON and a creation idempotency key. Persist the returned
   store ID. If the response is lost, retry the same request/key to recover it.
2. Upload all selected images in one multipart batch using the returned store ID
   and a separate upload key. Image uploads require an existing store; creation
   does not accept image bytes or external image URLs.
3. Fetch store detail after success/retry to obtain the current complete set.

A batch validates every file before writing. Metadata, file markers, audit and
idempotency responses commit in the same serializable database transaction.
Disk writes are prepared before commit and compensated on handled failures;
filesystem changes are not part of SQL Server's transaction. Store creation
and upload are separate transactions: failed upload leaves the successfully
created store and any previously saved images/link intact. Display creation and
upload results separately; do not report successful image upload from store
creation alone. Retry transient upload failures with the same ordered file bytes
and key. Failed attempts do not reserve a successful operation key.

The upload fingerprint includes store/organization and SHA-256 of each original
file's bytes in submitted order; filenames, declared MIME and multipart boundary
are not authoritative or part of identity. Same-key/same-payload success replays
its original image IDs without creating files, even when the store is now full.
Changed bytes/order/count or changed actor scope under the same key returns 409.
As with other alpha writes, replayed metadata is a historical snapshot; an image
may have been removed since that upload, so refresh detail. Removing an already
absent image is successful, including under a new delete key. An existing image targeted through a different store returns 404 and is not
removed. Storage and metadata deletion are atomic; a
failure leaves both intact. Store deletion is blocked while images exist; remove
them explicitly first. Concurrent uploads are protected by serializable range
reads and a unique `(StoreId, DisplayOrder)` index with bounded slots; retry a
conflict after refreshing state.

### Access, validation and errors

PlatformAdmin can create/update a Maps link or add/remove images across
organizations; Owner/Admin can do so only in their own organization. Managers
and cashiers cannot mutate this metadata. Existing list scope remains unchanged. Detail and binary reads
reuse the current store scope: platform inspection across organizations,
organization admins in their own organization, Manager's assigned selected
active store, cashier's currently assigned active store. Removing an assignment
removes image access. URLs are authenticated API routes, not public/static URLs;
do not put bearer tokens in query strings. A frontend server proxy should stream
these responses with its server-held bearer token and no-store headers, or use
authorized fetch and temporary object URLs with appropriate cleanup.

Limits are fixed by `StoreMediaPolicy`:

- Maximum 8 images per store, maximum 8 files per upload; at least one required.
- Input and sanitized stored file each at most 5 MiB (5,242,880 bytes).
- JPEG and PNG only, identified from actual contents and fully decoded. Declared
  MIME and filename extensions are ignored. GIF, SVG, WebP and other formats are
  rejected. Animated PNGs are rejected.
- At most 8192 pixels per side and 16,000,000 pixels total. Files are re-encoded
  to remove EXIF/GPS metadata and trailing content. JPEG is re-encoded at quality
  90, so stored bytes may change.
- Entire multipart request at most 43 MiB (45,088,768 bytes), including framing.
- Maps links at most 2048 characters, HTTPS, port 443, no userinfo or fragment.
  Supported hosts/paths: `google.com/maps`, `www.google.com/maps` (and their
  `/maps/...` paths), `maps.google.com`, `maps.app.goo.gl/<alphanumeric token>`,
  `goo.gl/maps/<alphanumeric token>`. Queries are allowed. Other domains,
  country-domain variants, suffix lookalikes and other goo.gl paths are rejected.
  URLs are stored as inert metadata and **never fetched or resolved** server-side.

ProblemDetails errors follow existing alpha behavior: 400 for invalid URL/file,
empty/oversized file, unsupported format/dimensions, invalid batch or key; 401
for missing/expired/revoked authentication; 403 for role/organization/store scope;
404 for missing store or image on read; 409 for count overflow, changed retry
payload, concurrency/database conflicts or deleting a store with dependencies;
500 for unexpected I/O/persistence failure, with no internal details exposed.
HTTP transport/proxy request-size enforcement may return 413 before MVC; clients
must handle that response without assuming the normal JSON envelope. Failed
operations must not be presented as successful uploads.

### Migration, configuration and storage deployment

Apply `20261202155533_AlphaStoreLocationMedia` after `20261201194257_AlphaStoreTax`
**before deploying this backend**. The reviewed-script candidate is
`UnifiedPOS.Infrastructure/Databases/Migrations/AlphaStoreLocationMedia.sql`,
idempotent from AlphaStoreTax to AlphaStoreLocationMedia. The migration was subsequently applied on explicit user authorization to the
database configured by the API development user secrets, together with its
pending AlphaStoreTax prerequisite; migration history confirmed none pending.
Other deployment environments still require application of this migration. The migration
adds nullable `Location.GoogleMapsUrl` and new `StoreLocationImage` and
`StoreImageFile` tables. Existing records are preserved. Down refuses to discard
existing Maps links or images; prefer forward repair.

Production dependency injection uses `LocalStoreImageStorage`. Like the health
portal's attachment flow, new files use GUID filenames in `UploadAttachments`.
`StoreImages:RootPath` in appsettings.json configures the physical directory;
relative paths resolve against the application's working directory. An absolute
path outside the deployment directory is recommended on IIS so redeployment
cannot remove uploads. `StoreImageFile.Contents` is empty for new disk-backed
images; existing non-empty database images remain readable and deletable without
a data migration. Metadata lists never load file bytes. No schema change is needed.

The upload response retains `fileName` and the existing authenticated `url`.
For direct IIS access, create an `UploadAttachments` virtual directory pointing
to the configured physical folder and use `/UploadAttachments/{fileName}` for new
uploads. This direct URL is public if anonymous access is enabled; existing API
URLs continue enforcing tenant/store authorization. Legacy database images are
available through the API until explicitly migrated. Application static-file
middleware is not enabled. Disable directory browsing and script execution for
the virtual directory, and allow only JPEG/PNG static content.

The application pool needs Modify permission on the upload directory and the
sibling `<RootPath>.transactions` staging directory. Do not expose staging through
IIS. New writes use temporary files and non-overwriting renames. Failed operations
remove newly published files; deletions are moved into staging and restored on
rollback. After commit, staged deletions are removed; failed staging cleanup is
logged. Organization deletion stages only that organization's local images.

Filesystem and SQL commits cannot be atomic across a process/machine crash. If
the process stops during a mutation, reconcile GUID files and staging backups
against committed metadata before deleting anything. A `.deleted` backup name
includes the original filename: restore it if its database marker still exists,
otherwise remove it. A published GUID file with no committed metadata is an
orphan. Do not automatically delete recent unreferenced files during live writes.
All API instances must share the same upload/staging storage and database.
Back up the files and database consistently; allow up to 40 MiB of images per
store plus temporary space. Runtime upload folders are excluded from Git/publish.

Image decoding and sanitization use SkiaSharp, with native runtime assets for
Windows (including IIS), macOS, and Linux. Publish the complete output directory,
including native assets; copying only managed DLLs is insufficient. No Six Labors
license is required. JPEG/PNG uploads are decoded and re-encoded to strip metadata
and trailing payloads, with dimension, pixel, frame, and file-size limits enforced.

Configure reverse proxy/IIS request limits to allow at least 45,088,768 bytes if
supporting a full batch (IIS `maxAllowedContentLength` and ingress equivalents);
the endpoint enforces its own 43 MiB ceiling. Provision ASP.NET multipart temp
storage (`ASPNETCORE_TEMP` or the host's temp directory) with restricted access
and sufficient disk space; standard form buffering can spill to disk before
application validation, and request disposal removes those temporary buffers.
Use HTTPS and retain existing session middleware, no-store policy and rate limits.
Run tests with `POS_TEST_SQLSERVER` set to a **disposable** SQL Server to execute
transaction rollback/relational constraints tests before rollout.

## PlatformAdmin administrative permissions

This policy explicitly supersedes the initial read-only platform policy for the
administrative and catalog actions below. Role numbers and bearer identity do
not change. PlatformAdmin keeps its own user ID, home organization and session;
there is no tenant impersonation, selected-store requirement or claim rewriting.

| Action | PlatformAdmin (4) | Owner/Admin (0/1) | Manager (2) | Cashier (3) |
|---|---|---|---|---|
| Create organizations | Any target | No | No | No |
| Update organization name (currency immutable) | Any target | Own organization | No | No |
| Delete organization | Existing dependency checks | No | No | No |
| Create/update/delete stores; configure tax/Maps/images | Any target organization | Own organization | Read scoped store | Read own store |
| Create/update/delete registers | Any target store | Own organization | Selected assigned active store | Read assigned registers |
| Create/delete accounts and replace assignments | Tenant roles 0–3 in target organization | Own Managers/Cashiers only | Cashiers in selected assigned active store | No |
| Replace register/cashier memberships | Target store's active cashiers | Own stores' active cashiers | Selected assigned active store | No |
| Create alpha products | Target store | Any own store | Selected assigned active store | Own store/register quick-add with barcode |
| Review pending products | Target product / organization queue | Own organization | Selected assigned active origin store | No |
| Delete eligible Pending products | Target product, including originless legacy records | Own organization, including originless legacy records | Selected assigned active origin store | No |
| Read corresponding directories/details/images | Across organizations | Own organization | Existing assignment/selection scope | Existing assignment/register scope |
| Quote/save/complete cashier drafts and cashier lookup | No | No | No | Existing owning cashier scope |
| Select assigned active store | No | No | Own live server session | No |
| Delete unfinished drafts | No | No | Existing selected-store scope | Existing owning cashier scope |
| Product editing, merge, stock/payment mutations | No new permission | Existing legacy rules | Existing legacy rules | Existing legacy rules |
| Create/promote/manage PlatformAdmin accounts via tenant APIs | No | No | No | No |

Organization directory continues to omit the platform account's administrative
home organization, as before. Explicit target routes can still resolve it.
Financial/history inspection remains read-only. Completed sales remain immutable.

### Routes, target resolution and request bodies

Unless explicitly stated otherwise, paths use `/api/v1/alpha`. JSON writes keep
`Authorization: Bearer ...`, `Content-Type: application/json`, UUID
`Idempotency-Key`, HTTP 200 success envelopes and existing ProblemDetails errors.
No administrative route accepts a replacement actor, session, organization claim
or role claim. Existing field limits and confirmation requirements still apply.

| Method/path | Request | `data` result / target authority |
|---|---|---|
| POST `/organizations` | `{name,currency}` | OrganizationView; new target |
| PUT `/organizations/{org}` | `{name,currency}` | OrganizationView; route org; currency changes still 409 |
| POST `/organizations/{org}/stores` | LocationRequest | StoreView; route org |
| PUT `/organizations/{org}/stores/{store}` | Complete LocationRequest | StoreView; store must belong to route org |
| PUT `/organizations/{org}/stores/{store}/google-maps` | `{googleMapsUrl: string|null}` | StoreView; route org/store relationship validated |
| POST `/organizations/{org}/stores/{store}/location-images` | Multipart repeated `files` | StoreImageView[]; org/store relationship validated |
| DELETE `/organizations/{org}/stores/{store}/location-images/{image}` | No body | null; validates org/store; existing image in another store is 404 |
| GET `/stores/{store}/location-images/{image}` | No body | Authenticated binary; image must belong to store |
| POST `/stores/{store}/registers` | `{name,isActive}` | RegisterView; organization derived from stored store |
| PUT `/stores/{store}/registers/{register}` | `{name,isActive}` | RegisterView; register must belong to store |
| PUT `/stores/{store}/registers/{register}/cashiers` | `{cashierIds: UUID[]}` | `{registerId,cashierIds}`; register and all selected active cashiers must belong to store |
| POST `/organizations/{org}/accounts` | AccountInput | AccountView; route org; role restricted to 0–3 |
| PUT `/accounts/{account}/assignments` | `{storeIds: UUID[],registerIds: UUID[]}` | AccountView; organization/role derived from stored account |
| DELETE `/records/{kind}/{id}` | No body; kind=organization/store/register/user | null; tenant derived from authoritative record/store; dependencies and self-account safeguards apply |
| POST `/products` | ProductInput | ProductView; organization derived from validated storeId |
| DELETE `/products/{product}` | No body | null; organization/origin derived from product; Synced/dependent products remain 409 |
| GET `/api/v1/catalog/review-queue?organizationId={org}` | Existing pagination parameters | Directory of ReviewQueueItem; organizationId REQUIRED for PlatformAdmin |
| POST `/api/v1/catalog/products/{product}/review` | `{approved: boolean,reason: string}` | Legacy ProductResponse; organization/origin derived from product |

All existing alpha read routes remain usable for PlatformAdmin, including
`GET /organizations/{org}/stores`, `/organizations/{org}/stores/{store}/registers`,
`/organizations/{org}/accounts[?storeId=...]`,
`/organizations/{org}/products?status=pending|synced[&storeId=...]`,
`/products/{id}`, `/records/{organization|store|register|user}/{id}`, and
`/organizations/{org}/inspection/{kind}`. A nested store filter must belong to
the route organization. PlatformAdmin does not use `/selected-store` or the
cashier `/registers/{id}/lookup/{code}` endpoint.

The **only added parameter** is optional `organizationId` on the existing legacy
review-queue GET. It is required for PlatformAdmin; missing is 400, nonexistent
organization is 404. Other authorized reviewers may omit it as before; supplying
a foreign organization is 403. No other request shape changed. Only the exact
review-queue GET and UUID-addressed review POST are exempted from PlatformAdmin's
legacy API restriction. This does not open legacy catalog product editing,
category mutations, merge, inventory or payment endpoints.

Example store creation, including actual tax configuration:

```json
{
  "name": "Central",
  "address": "12 Main Road",
  "timeZoneId": "Asia/Karachi",
  "isActive": true,
  "googleMapsUrl": "https://maps.app.goo.gl/AbC123",
  "taxEnabled": true,
  "taxRateBasisPoints": 1800,
  "taxMode": 0
}
```

POST it to `/organizations/{targetOrg}/stores`; use a separate key for multipart
upload afterward. Existing image sequencing, authenticated access, size/count/
format limits, Maps allowlist, no-fetch policy and failure handling are unchanged.
The complete tax triple is still required when any tax field is supplied; tax
revision and cashier quote-review requirements cannot be bypassed by PlatformAdmin.

Account creation example, POST `/organizations/{targetOrg}/accounts`:

```json
{
  "name": "Alex",
  "userName": "alex.cashier",
  "password": "<9–128 characters supplied securely>",
  "role": 3,
  "storeIds": ["11111111-1111-1111-1111-111111111111"],
  "registerIds": ["22222222-2222-2222-2222-222222222222"]
}
```

Role 0/1 creation requires empty storeIds/registerIds. Role 2 supports multiple
active stores in the target organization and no registers. Role 3 creation
requires exactly one active target-organization store; all supplied registers
must be active and belong to it. Assignment PUT replaces both arrays atomically
and revokes target sessions. It can unassign a cashier with both arrays empty;
that removes store access. Register/cashier PUT replaces membership for that
register only and revokes affected sessions. Foreign-organization account/store/
register combinations are rejected, not reassigned across tenants. Tenant APIs
cannot change account roles, edit account credentials/status/name, create role 4,
manage role-4 assignments, or delete the real actor's own account. No new account
editing or promotion endpoint was added.

Product creation example, POST `/products`:

```json
{
  "storeId": "11111111-1111-1111-1111-111111111111",
  "name": "Cocoa",
  "sku": "COCOA-100",
  "barcode": "1234567890123",
  "category": "Pantry",
  "description": "100 g",
  "confirmedSimilarIds": []
}
```

PlatformAdmin and Owner/Admin may omit registerId. If supplied it must belong to the target
store. Confirmed similar IDs must belong to the target organization. Existing
normalized-name/SKU/barcode uniqueness is checked within that organization;
identical codes in unrelated organizations remain valid. Similar-name 409
responses still require explicit confirmation by IDs; exact duplicates cannot
be confirmed away. New products remain `syncStatus: "pending"`. Creating as
PlatformAdmin does not pretend to be a cashier or generate a cashier review.

Review example, POST `/api/v1/catalog/products/{product}/review`:

```json
{"approved":true,"reason":"Verified catalog metadata"}
```

`reason` is required, maximum 300 characters. The product must already be pending
manager review; otherwise 409. Approval clears PendingReview and activates the
product; rejection clears PendingReview and deactivates it. ReviewedBy is the
actual platform user. Neither action sets SyncedOn, so a newly reviewed product
remains Pending in alpha's Pending/Synced directories. A product with a stored
origin outside its organization is rejected. Deletion still respects historical
references, synchronization state and existing dependency checks. There is no
new product-edit endpoint.

### Response shapes

Existing StoreView and StoreImageView schemas are unchanged. Other `data` shapes:

```text
OrganizationView: {id,name,currency}
RegisterView: {id,storeId,name,isActive}
AccountView: {id,name,userName,role,isActive,storeIds,registerIds}
ProductView: {id,organizationId,storeId,name,sku,barcode,category,description,syncStatus,createdAt,reviewStatus}
ReviewQueueItem: {id,name,sku,barcode,price,categoryId,submittedAtLocationId,createdOn}
ProductResponse (legacy review result):
  {id,categoryId,parentProductId,name,sku,barcode,price,minimumAge,isTaxable,isActive,mergedIntoId}
Directory: {items: [...],totalCount,currentPage,pageSize}
```

ReviewQueueItem.createdOn is the existing legacy field, not ProductView.createdAt.
Fetch the alpha product afterward for syncStatus; do not infer Synced from a
successful review response. Passwords, PINs, tokens and credential hashes are
never returned in these administrative contracts.

### Idempotency, audit and rollout

Mutation keys remain namespaced by action and real actor. The operation ledger
stays in the actor's home organization; target scope is bound by route IDs or
body/record IDs in the fingerprint. Reusing a key for the same operation with a
changed organization/store/product/account or payload returns 409. Same-key,
same-payload success replays without duplication; refreshed reads remain necessary.
Platform and tenant review use the live-session/scope guard. Existing tenant review operation key names remain unchanged; their scope fingerprints now include live assignments and selection (also applies to legacy Register.Save). Pre-upgrade review keys may return 409; use a new key only after checking the persisted result. Revoked sessions cannot replay administrative or review writes. Sensitive account-creation fingerprints retain the existing
credential-hashing pattern; no raw credentials enter operation responses/audits.

Audits identify the actual ActorId and **target** OrganizationId and
LocationId where applicable. Target records are never assigned to the platform
home organization as a shortcut. Nested relationship failures return 400 or 404;
unauthorized roles/tenant scope remain 403. Dependency, duplicate, Synced deletion,
stale/concurrent or key-conflict failures remain 409. Existing safeguards are
not bypassed for role 4.

This permission extension needs **no new database migration or configuration**.
Existing alpha/tax/store-media migrations must already be installed. The
image runtime assets, image access and storage/proxy requirements
above still apply. No production migrations, data resets or service deployment
are performed as part of this extension. Deploy the tested backend normally;
then update frontend role guards, navigation and exact API proxy allowlists.


## Organization administration hierarchy and review status (2026-12-03)

The role/action matrix above applies to backend service guards as well as HTTP
routes. Owner/Admin do not require store assignments or selected-store context.
All nested organization/store/register/account/product IDs are checked against
persisted relationships. Managers retain their assigned, selected active store;
cashier checkout remains limited to the owning cashier and assigned register.
Owner/Admin cannot create, promote, reassign or delete Owner/Admin/PlatformAdmin
accounts. AssignmentInput has no role field; no tenant role promotion endpoint
is added. Organization creation/deletion remains PlatformAdmin-only.

### Exact organization-admin examples

Use the existing bearer authentication and a fresh UUID Idempotency-Key for each
logical write, retaining that key for retries. All paths below are complete.
Responses remain `{ "success": true, "data": <view below>, "message": "" }`.
The schemas and existing limits above remain authoritative.

| Method and route | JSON body | data |
|---|---|---|
| PUT `/api/v1/alpha/organizations/{ownOrg}` | `{"name":"Retail Group","currency":"PKR"}` | OrganizationView; supply existing currency |
| POST `/api/v1/alpha/organizations/{ownOrg}/stores` | `{"name":"North","address":"12 Main Road","timeZoneId":"Asia/Karachi","isActive":true}` | StoreView |
| PUT `/api/v1/alpha/organizations/{ownOrg}/stores/{store}` | Complete LocationRequest, including existing descriptive values; optional complete tax group and Maps URL | StoreView; existing full-update semantics remain |
| POST `/api/v1/alpha/stores/{store}/registers` | `{"name":"Till 2","isActive":true}` | RegisterView |
| PUT `/api/v1/alpha/stores/{store}/registers/{register}` | `{"name":"Till 2 updated","isActive":true}` | RegisterView |
| POST `/api/v1/alpha/organizations/{ownOrg}/accounts` | `{"name":"Store lead","userName":"north.manager","password":"<securely supplied 9–128 characters>","role":2,"storeIds":["<storeA>","<storeB>"],"registerIds":[]}` | AccountView |
| POST `/api/v1/alpha/organizations/{ownOrg}/accounts` | `{"name":"Cashier","userName":"north.cashier","password":"<securely supplied 9–128 characters>","role":3,"storeIds":["<storeA>"],"registerIds":["<registerA>"]}` | AccountView |
| PUT `/api/v1/alpha/accounts/{manager}/assignments` | `{"storeIds":["<storeA>","<storeB>"],"registerIds":[]}` | AccountView |
| PUT `/api/v1/alpha/accounts/{cashier}/assignments` | `{"storeIds":["<storeB>"],"registerIds":["<registerB>"]}` | AccountView; exactly one store, all registers in it |
| PUT `/api/v1/alpha/stores/{store}/registers/{register}/cashiers` | `{"cashierIds":["<cashierA>","<cashierB>"]}` | `{registerId,cashierIds}` |
| POST `/api/v1/alpha/products` | `{"storeId":"<storeB>","name":"Green Tea","sku":"TEA-GREEN","barcode":"12345678","category":"Grocery","description":"Loose leaf","confirmedSimilarIds":[]}` | ProductView; syncStatus pending, reviewStatus not-required |
| GET `/api/v1/catalog/review-queue?organizationId={ownOrg}&currentPage=1&pageSize=25` | none; organizationId optional for Owner/Admin | Directory of ReviewQueueItem |
| POST `/api/v1/catalog/products/{product}/review` | `{"approved":true,"reason":"Checked metadata"}` or `{"approved":false,"reason":"Incorrect barcode"}` | Existing ProductResponse; refetch alpha ProductView for reviewStatus |
| DELETE `/api/v1/alpha/products/{product}` | none | null; only Pending, no dependencies |
| DELETE `/api/v1/alpha/records/{kind}/{id}` | none; kind store/register/user | null; dependencies block; user restricted to Manager/Cashier; self deletion forbidden |

Replace angle-bracket ID placeholders with actual UUIDs. Account assignment
replacement revokes all target sessions. Register membership changes revoke
sessions of affected cashiers while preserving their other register memberships.
A cashier may have zero registers but exactly one store; to remove all register
access submit that store with `registerIds:[]`. No selected-store call is needed
for an organization admin switching between its store management pages.

Existing legacy register POST/PUT `/api/v1/locations/{locationId}/registers[/{id}]`
also accepts Owner/Admin in their organization, preserving RegisterResponse
`{id,locationId,name,isActive}`. PUT `/api/v1/users/{cashier}/registers` with
`{registerIds:[...]}` accepts Owner/Admin and delegates to the same alpha
assignment validation/revocation. Prefer alpha routes for new UI integration.
Legacy user creation/location assignment contracts remain Manager-account
contracts; use alpha for cashier creation and moving a cashier between stores.

### Authoritative ProductView.reviewStatus

Every alpha product list/detail/lookup and creation ProductView now adds the
string `reviewStatus`. It is independent of `syncStatus`:

| Value | Persisted source |
|---|---|
| `pending` | PendingReview true (takes precedence) |
| `approved` | PendingReview false, ReviewedOn and ReviewedBy present, IsActive true |
| `rejected` | PendingReview false, ReviewedOn and ReviewedBy present, IsActive false |
| `not-required` | No complete persisted review metadata and not PendingReview; includes never-reviewed historical records and administrative creations |

This derives the existing review lifecycle; it does not backfill an approval
for historical products. Review uses the persisted IsActive outcome alongside
review metadata. No queue membership or sync timestamp implies approval.
List `/api/v1/alpha/organizations/{org}/products?status=pending`, detail
`/api/v1/alpha/products/{id}`, and cashier lookup
`/api/v1/alpha/registers/{register}/lookup/{code}` return the same field.
For example an approved unsynced product includes
`{"syncStatus":"pending","reviewStatus":"approved"}`; a reviewed rejection
includes `{"syncStatus":"pending","reviewStatus":"rejected"}`.
Approval never sets SyncedOn. Rejected/inactive products remain unavailable to
cashier lookup under its existing availability filters; detail/list still expose
their reviewStatus. No new migration, data rewrite or synchronization control is
introduced. Existing deployment dependencies and validation results are recorded
in ALPHA_VALIDATION.md.


## Organization category dropdown

`GET /api/v1/alpha/organizations/{organizationId}/categories?currentPage=1&pageSize=25&searchString=pan`
requires a bearer token and no request body or Idempotency-Key. `organizationId` is
an explicit UUID path parameter. Optional query parameters: `currentPage` defaults
to 1 (1–1,000,000), `pageSize` defaults to 25 (1–100), `searchString` is a maximum
100-character case-insensitive substring of the category name. Omitted or empty
search returns all categories. Search is not trimmed. Results are ordered by
uppercase name ascending, then name ascending, then ID ascending (database
collation governs name comparisons). `totalCount` counts matching categories
before pagination; an empty or out-of-range page returns an empty `items` array.

HTTP 200 example:

```json
{"success":true,"data":{"items":[{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","name":"Pantry"}],"totalCount":1,"currentPage":1,"pageSize":25},"message":""}
```

Each item contains only `id` (UUID) and `name` (string). Categories come directly
from the existing organization-scoped Category table, including those with no
products. The directory is shared across stores of the authorized organization.
There is no storeId or status parameter.

Access follows alpha shared catalog reads: PlatformAdmin may explicitly target
any existing organization without store assignments/selection; Owner/Admin may
read their own organization without assignments/selection. Manager requires a
current non-revoked, unexpired session with a selected, currently assigned active
store in that organization. Cashier requires exactly one currently assigned
active store in that organization, matching product directory rules; this read
does not require a register ID. Every tenant role is forbidden from targeting
another organization. Inactive actors or role mismatches are forbidden.

Errors use existing ProblemDetails: 400 for query validation, 401 for missing or
invalid authentication (also expired/revoked Manager selection session), 403 for
scope/assignment denial, 404 for an authorized nonexistent organization. Invalid
UUID path syntax does not match the route (404). Responses retain alpha
`Cache-Control: no-store, private`. This GET makes no category/product changes.
No category editing/deletion or database migration is introduced. Product saving
continues to reuse/create the category atomically in its existing transaction.

For the product creation dropdown, load this endpoint for the form's target
organization, use `id` as the option key and display `name`; submit the selected
**name** in the existing `ProductInput.category` string. Product creation does
not accept a categoryId instead of category. Fetch subsequent pages when needed,
reset pagination when search changes, and discard options when changing tenant.
An empty list is valid; retain the existing category-name entry/create flow.
Keep authorization failures authoritative. No frontend project changes accompany
this backend contract.


## Endpoint lifecycle audit (2026-12-04)

The [complete endpoint inventory](ALPHA_ENDPOINT_INVENTORY.md) records each
method/path, purpose, callers, dependencies and retention decision across all
personas. No endpoints were removed: the legacy direct acceptance runner still
calls many routes, and external/operational consumers of the remaining legacy
routes are uncertain. Published OpenAPI includes compatibility routes outside
the supported alpha UI; it does not authorize connecting those operations to
local completion. PIN login remains a 410 tombstone and offline replay a 503
rejection. Existing session/register selection and all alpha/review routes stay
unchanged. No service/DTO, schema, migration or historical data was deleted.

The current frontend allowlist's 34 method/pattern pairs resolve to 37 backend
operation templates; password login/refresh/logout are separately preserved.
The category GET is implemented but awaits frontend allowlisting and form
adoption. The old direct `scripts/real-api-smoke.mjs` runner in the frontend
repository needs separate retirement/migration; its legacy Cashier-creation and
financial workflow must not be treated as current alpha acceptance. Frontend
source was not changed. See the inventory for consumer questions and
ALPHA_VALIDATION.md for actual checks and limits.

## Organization discount configuration (2026-12-04)

The complete production contract, 20 typed benefit schemas, defaults, exact
preview mapping, validation, revisions/lifecycle, readiness codes, schedule/DST
semantics and rollout are in [ALPHA_DISCOUNTS.md](ALPHA_DISCOUNTS.md). This is
configuration/management only; it does not integrate with cashier quote, draft,
completion, existing legacy discount endpoints, payments or inventory.

All nine organization-scoped discount/policy endpoints are PlatformAdmin-only,
including reads. Target the explicit route organization, never the actor's home
organization. Other personas receive 403; no selection or assignments are
required for platform. Every store/category/product reference is tenant-checked
and guarded by composite FKs. Individual offers cannot overwrite global product
exclusions. Unknown/untyped input properties are rejected.

Minimal POST `/organizations/{org}/discounts` body:

```json
{"name":"Summer","benefit":{"type":"percentage","basisPoints":1250}}
```

Optional rules default to all eligible products/stores, both channels, manual,
everyone, unrestricted dates/limits, exclusive combination and Draft lifecycle.
Amounts are integer organization-currency minor units, percentages integer basis
points. PUT requires expectedRevision plus a full configuration: omitting a rule
clears it. Lifecycle is draft/configured/paused/archived, with no active/live
state. Readiness and lifecycle are separate; executable is always false, with
`discount-application-not-implemented` and applicable dependency blockers.
Historical versions and audits are retained; archive is terminal and there is no
hard-delete management route. The existing full-organization purge includes the
new dependent tables atomically; no purge was executed during implementation.

Deploy additive migration `20261203220348_AlphaDiscountConfiguration` before
these endpoints are used. See the idempotent script and ALPHA_VALIDATION.md.
Existing drafts/completed records are neither migrated nor repriced.

## Product pricing and editing (2026-12-15)

Products now carry an authoritative price, and quotes and drafts charge it by default. A cashier no longer has to type a price, and a price that differs from the server price is recorded as a reasoned override.

### Routes and role matrix

| Route | PlatformAdmin (4) | Owner (0) / Admin (1) | Manager (2) | Cashier (3) |
|---|---|---|---|---|
| PUT `/products/{id}` | Any organization | Own organization | Only Pending products that originated in the selected store | 403 |
| GET `/stores/{store}/products/{id}/price` | Any store | Own organization stores | Selected store | Own assigned store |
| PUT `/stores/{store}/products/{id}/price` | Any store | Own organization stores | Selected store | 403 |
| POST `/drafts/{id}/quote`, PUT `/drafts/{id}` | 403 (never performs cashier operations) | 403 | 403 | Assigned register |

PUT routes require a UUID `Idempotency-Key`. Every successful mutation is audited: `Alpha.Product.Updated`, `Alpha.Product.UpdatedWithPrice`, `Alpha.StorePrice.Saved` or `Alpha.StorePrice.Cleared`.

### PUT `/products/{id}`

```json
{"expectedRevision":1,"name":"Coffee Beans","category":"Groceries","description":"Whole beans","priceCents":45000,"currency":"PKR","isActive":true}
```

Response: `ProductView`, for example `{"id":"…","name":"Coffee Beans","sku":"COFFEE-001","barcode":"1234567890123","syncStatus":"pending","priceCents":45000,"currency":"PKR","revision":2,"isActive":true,"storePriceCents":null,…}`.

- SKU and barcode cannot be changed through this endpoint.
- `priceCents` is 0–10,000,000,000 minor units, or `null` to leave the product unpriced. `currency` must equal the organization currency, otherwise 400. Prices are never converted.
- Synced products: Thrive owns `name`, `category` and `description`, so changing any of them returns 409. `priceCents` and `isActive` stay editable.
- A stale `expectedRevision` returns 409, and so does a name that normalizes to another product's name. Age-restricted or merged products return 404.
- Edits through the legacy catalog endpoint also advance `revision`. The legacy decimal price and `priceCents` are kept equal, because every supported currency has two minor digits.

### Store price override

GET response, also returned by PUT:

```json
{"storeId":"…","productId":"…","currency":"PKR","catalogPriceCents":45000,"storePriceCents":42000,"effectivePriceCents":42000,"revision":1}
```

PUT body: `{"expectedRevision":0,"priceCents":42000,"currency":"PKR"}`. Use `expectedRevision: 0` when no override exists yet. `"priceCents": null` clears the override; the record is kept, so its revision keeps increasing. Register lookup (`/registers/{register}/lookup/{code}`) fills `storePriceCents` when an override exists.

### Quote and draft pricing

`DraftLineInput` is `{productId,quantity,unitPriceCents?,priceOverrideReason?}`.

- **Omit `unitPriceCents`:** the line is charged the server price (the store override, otherwise the catalog price), with `priceSource: "catalog"`. An unpriced product returns 400.
- **Send the server price:** treated exactly like omitting it.
- **Send a different price:** this is an override. `priceOverrideReason` (1–200 characters after trimming) is required, otherwise 400. The line is stored with `priceSource: "override"`, the entered price, `serverPriceCents` (the price at save time, or null if unpriced) and the reason.
- A server price in a different currency from the request returns 400.

`QuoteView.lines` is `[{productId,quantity,unitPriceCents,serverPriceCents,priceSource,lineTotalCents}]`. The resolved prices are part of the quote fingerprint, so changing a catalog or store price after quoting makes saving with that quote return 409.

`DraftView.lines[]` adds `priceSource`, `serverPriceCents` and `priceOverrideReason`. `calculationBasis` is now `server-catalog-price`, or `includes-price-override` when any line is an override. It no longer returns `local-entered-price-estimate`.

Prices are fixed when the draft is saved. Completion does not reprice, so completed sales stay immutable.

### Errors

400 (validation, currency mismatch, missing override reason, unpriced product), 401 (session), 403 (persona or scope), 404 (missing, merged or age-restricted product, or a missing store), 409 (stale revision, Thrive-owned field, duplicate normalized name, stale quote, idempotency key reused with a different payload). Rate limiting (429) follows the existing alpha policy. Errors are ProblemDetails.

### Migration

Additive migration `20261214202235_AlphaProductPricing`; the idempotent script is `Databases/Migrations/AlphaProductPricing.sql`. It does the following:

- Adds `Product.PriceCents`, `Currency` and `Revision` (default 1).
- Adds the `StoreProductPrice` table.
- Adds `CheckoutDraftLine.ServerPriceCents`, `PriceSource` and `PriceOverrideReason`.
- Backfills `PriceCents` and `Currency` from legacy prices above 0. A zero legacy price stays unpriced.
- Marks every existing draft and completed-sale line as `override`, since those prices were entered by hand. No totals or other completed-sale fields are rewritten.

Apply the migration before deploying the frontend that omits `unitPriceCents`.

## Tender recording at completion (2026-12-15)

`POST /drafts/{id}/complete` can now record how the customer paid. This is bookkeeping only: there is no gateway processing, authorization, settlement or offline replay, and no card data is accepted or returned.

### Role matrix

| PlatformAdmin (4) | Owner (0) / Admin (1) | Manager (2) | Cashier (3) |
|---|---|---|---|
| 403 | 403 | 403 | Owning cashier on the draft's currently assigned register |

### Request

```json
{"expectedRevision":2,"tenders":[{"method":"cash","amountCents":15000,"cashReceivedCents":20000},{"method":"card-external","amountCents":10000}]}
```

- `tenders` is optional. Leave it out and completion works exactly as before: `paymentStatus: "not-processed"`, `tenders: []`, `changeDueCents: 0`.
- When present, it holds 1–10 tenders. `method` is `cash` or `card-external`. `amountCents` is 1–10,000,000,000.
- The tender amounts must add up exactly to `totalCents`. Overpaid cash goes in `cashReceivedCents`, not `amountCents`.
- `cashReceivedCents` is only allowed on cash tenders and must be at least `amountCents`. If it's left out, the cash is assumed exact.
- `card-external` means the card was taken on a standalone terminal.

### Response additions on DraftView

```json
{"paymentStatus":"recorded-externally","changeDueCents":5000,"plannedCashCents":15000,"plannedCardCents":10000,
 "tenders":[{"method":"cash","amountCents":15000,"cashReceivedCents":20000,"changeCents":5000},{"method":"card-external","amountCents":10000,"cashReceivedCents":null,"changeCents":0}]}
```

The server computes the change. The recorded cash/card split replaces `plannedCashCents`/`plannedCardCents`, so both always describe the same sale. `paymentStatus` is `not-processed` or `recorded-externally`, and nothing is ever processed. Tenders are immutable once recorded: the persistence layer rejects any change or deletion, or a tender added to an already completed sale. A repeated completion returns the stored sale without recording tenders again. The cash tenders are what the shift's expected cash will use once shifts are built.

### Errors

400 (tender count, method, amounts, `cashReceivedCents` rules, sum not equal to the total), 401, 403 (persona or register scope), 404, 409 (stale revision, tax settings changed, idempotency key reused with a different payload). A failed request completes nothing and records no tenders.

### Migration

Additive migration `20261214204107_AlphaTenderRecording`; the idempotent script is `Databases/Migrations/AlphaTenderRecording.sql`. It adds `CheckoutDraft.PaymentStatus` (default `not-processed`) and `ChangeDueCents` (default 0), and the `CheckoutTender` table with check constraints and a restrictive foreign key. Existing completed sales keep `not-processed` with no tenders, which is accurate. The organization purge also removes tenders.


## Cash shifts, cash movements and day close (2026-12-15)

Drawer open and close endpoints have been removed from both Alpha and legacy shift controllers. Read endpoints retain historical shift data. Completing a sale does not require or update a shift. Closed shifts, cash movements and day closes are immutable at the persistence layer.

| Route | PlatformAdmin | Owner/Admin | Manager (selected store) | Cashier (assigned register) |
|---|---|---|---|---|
| GET `/registers/{id}/shifts/current` | read | ✓ | ✓ | ✓ |
| GET `/stores/{id}/shifts?status=open\|closed&registerId=` | read | ✓ | ✓ | own registers |
| GET `/shifts/{id}`, GET `/shifts/{id}/cash-movements` | read | ✓ | ✓ | own registers |
| POST `/shifts/{id}/cash-movements` | 403 | 403 | ✓ | ✓ |
| POST `/stores/{id}/day-closes` `{businessDate, note}` | 403 | ✓ | ✓ | 403 |
| GET `/stores/{id}/day-closes` | read | ✓ | ✓ | 403 |

```json
POST /shifts/{id}/cash-movements  {"expectedRevision":1,"type":"pay-out","amountCents":2000,"reason":"Milk for staff room"}
→ {"id":"…","shiftId":"…","type":"pay-out","amountCents":2000,"reason":"Milk for staff room","actorId":"…","actorName":"Sam","createdAt":"…"}

POST /shifts/{id}/close  {"expectedRevision":2,"countedCashCents":11800,"note":""}
→ {"status":"closed","openingFloatCents":10000,"cashSalesCents":4000,"payInsCents":0,"payOutsCents":2000,"dropsCents":0,
   "expectedCashCents":12000,"countedCashCents":11800,"varianceCents":-200,"revision":3,…}
```

Expected cash = opening float + cash tenders + pay-ins − pay-outs − drops. Pay-outs and drops can't exceed expected cash. Only one shift can be open per register. Shift currency is the organization currency, and only sales in that currency count towards drawer cash.

The day close (Z report) uses the store's time zone business day, `[local midnight, next local midnight)`. It allows only one close per store and day and sums totals per currency, regardless of open shifts. Once a day is closed, completing a sale whose business day is that date returns 409.

Errors: 400 (amounts, types, reasons, date), 401, 403 (persona/scope), 404, 409 (shift already open, stale revision, day already closed, insufficient cash).

## Structured receipts (2026-12-15)

| Route | PlatformAdmin | Owner/Admin | Manager | Cashier |
|---|---|---|---|---|
| GET `/stores/{id}/receipt-settings` | ✓ | ✓ | selected store | 403 |
| PUT `/stores/{id}/receipt-settings` `{expectedRevision, header, footer, showTaxBreakdown}` | ✓ (store configuration, not financial) | ✓ | selected store | 403 |
| GET `/sales/{id}/receipt` | read | ✓ | selected store | own sale |

```json
{"saleId":"…","receiptNumber":42,"store":{"id":"…","name":"Main St","address":"…","header":"Thanks!","footer":"Returns within 30 days"},
 "completedAt":"…","timeZoneId":"America/Toronto","cashierName":"Sam","registerName":"Till 1","currency":"CAD",
 "lines":[{"productId":"…","name":"Coffee","sku":"COF","quantity":2,"unitPriceCents":125,"lineTotalCents":250,"priceSource":"catalog"}],
 "subtotalCents":225,"taxAmountCents":null,"taxEnabled":false,"taxRateBasisPoints":0,"taxMode":"Exclusive","totalCents":225,
 "tenders":[{"method":"cash","amountCents":225,"cashReceivedCents":300,"changeCents":75}],"changeDueCents":75,
 "paymentStatus":"recorded-externally","notice":"…not a fiscal receipt…","customerName":"Ana Ruiz",
 "discountCents":25,"discounts":[{"discountId":"…","discountRevision":3,"name":"Autumn 10%","source":"automatic","amountCents":25,"reason":null}]}
```

Receipt numbers are allocated per store at completion, are gapless within a store, and never reused. If `showTaxBreakdown` is false, `taxAmountCents` is null. A receipt for an uncompleted draft returns 409. Receipts never claim fiscal or gateway status.

## Stock, catalog summary and register devices (2026-12-15)

| Route | PlatformAdmin | Owner/Admin | Manager | Cashier |
|---|---|---|---|---|
| GET `/stores/{id}/stock?lowStockOnly=&searchString=` | read | ✓ | selected store | own store |
| POST `/stores/{id}/stock/adjustments` `{productId, quantityDelta, reason, note}` | 403 | ✓ | selected store | 403 |
| PUT `/stores/{id}/stock/{productId}/reorder-level` `{reorderLevel}` | 403 | ✓ | selected store | 403 |
| GET `/stores/{id}/stock/movements?productId=` | read | ✓ | selected store | 403 |
| GET `/organizations/{id}/catalog/summary?storeId=` | read | ✓ | selected store | 403 |
| POST `/registers/{id}/heartbeat` (no Idempotency-Key) | 403 | 403 | 403 | assigned register |
| PUT `/stores/{id}/registers/{registerId}/devices` `{receiptPrinter, scanner, cardTerminalLabel}` | 403 | ✓ | selected store | 403 |

Legacy local stock `status` is `untracked` (no stock row), `in-stock`, `low` (on hand ≤ reorder level) or `out-of-stock`. `reason` is `received`, `damaged`, `count` or `other`. An adjustment can't take on-hand below zero (409). Completing a sale does not update local stock. Existing local stock figures are not synchronized with Thrive. Every movement is immutable and audited.

A register is `online` if its heartbeat is within 2 minutes; the server writes `lastSeenAt` at most every 15 seconds. Device fields are descriptive labels only, with no pairing, credentials or payment.

## Reporting and dashboards (2026-12-15)

### Platform Activity dashboard

`GET /api/v1/alpha/platform/activity?period=week&currency=USD` is available to PlatformAdmin. Optional filters are `organizationId`, `storeId`, `period` (`today`, `week`, `month`, `year`; default `today`), and `currency` (`PKR`, `USD`, `EUR`, `GBP`, `AED`, `CAD`, `AUD`). Omit `organizationId` to include every organization accessible to PlatformAdmin. A store must belong to the requested organization when both IDs are provided. All periods and series use UTC. Current periods end at request time; previous periods have the same elapsed length, except `today` uses the same weekday one week earlier. Amounts are integer minor units. Each currency has a separate entry. Category amounts are pre-discount, pre-tax line totals, as in the existing overview. Basket is gross completed-sale total divided by transaction count. `financeCents` and `loyaltyPoints` are always `null` because those metrics are unsupported.

Example request: `GET /api/v1/alpha/platform/activity?organizationId=11111111-1111-1111-1111-111111111111&storeId=22222222-2222-2222-2222-222222222222&period=today&currency=USD`

Example `data` payload (the API's standard response envelope wraps this value):

```json
{
  "period": "today", "timeZoneId": "UTC",
  "organizationId": "11111111-1111-1111-1111-111111111111",
  "storeId": "22222222-2222-2222-2222-222222222222",
  "from": "2026-12-16T00:00:00Z", "to": "2026-12-16T12:00:00Z",
  "previousFrom": "2026-12-09T00:00:00Z", "previousTo": "2026-12-09T12:00:00Z",
  "currencies": [{
    "currency": "USD",
    "netSalesCents": {"current": 9000, "previous": 7000, "changeBasisPoints": 2857},
    "refundCents": {"current": 1000, "previous": 0, "changeBasisPoints": null},
    "transactions": {"current": 2, "previous": 1, "changeBasisPoints": 10000},
    "averageBasketCents": {"current": 5000, "previous": 7000, "changeBasisPoints": -2857},
    "series": [{"key": "00:00", "currentCents": 9000, "previousCents": 7000}, {"key": "01:00", "currentCents": 0, "previousCents": 0}, {"key": "02:00", "currentCents": 0, "previousCents": 0}, {"key": "03:00", "currentCents": 0, "previousCents": 0}, {"key": "04:00", "currentCents": 0, "previousCents": 0}, {"key": "05:00", "currentCents": 0, "previousCents": 0}, {"key": "06:00", "currentCents": 0, "previousCents": 0}, {"key": "07:00", "currentCents": 0, "previousCents": 0}, {"key": "08:00", "currentCents": 0, "previousCents": 0}, {"key": "09:00", "currentCents": 0, "previousCents": 0}, {"key": "10:00", "currentCents": 0, "previousCents": 0}, {"key": "11:00", "currentCents": 0, "previousCents": 0}, {"key": "12:00", "currentCents": 0, "previousCents": 0}, {"key": "13:00", "currentCents": 0, "previousCents": 0}, {"key": "14:00", "currentCents": 0, "previousCents": 0}, {"key": "15:00", "currentCents": 0, "previousCents": 0}, {"key": "16:00", "currentCents": 0, "previousCents": 0}, {"key": "17:00", "currentCents": 0, "previousCents": 0}, {"key": "18:00", "currentCents": 0, "previousCents": 0}, {"key": "19:00", "currentCents": 0, "previousCents": 0}, {"key": "20:00", "currentCents": 0, "previousCents": 0}, {"key": "21:00", "currentCents": 0, "previousCents": 0}, {"key": "22:00", "currentCents": 0, "previousCents": 0}, {"key": "23:00", "currentCents": 0, "previousCents": 0}],
    "categories": [{"categoryId": "33333333-3333-3333-3333-333333333333", "name": "Food", "amountCents": 10000, "shareBasisPoints": 10000, "previousAmountCents": 8000, "changeBasisPoints": 2500}],
    "storeRanking": [{"storeId": "22222222-2222-2222-2222-222222222222", "name": "Main", "netSalesCents": 9000, "transactions": 2, "averageBasketCents": 5000, "growthBasisPoints": 2857}],
    "financeCents": null, "loyaltyPoints": null
  }],
  "generatedAt": "2026-12-16T12:00:00Z"
}
```

For `today`, `series` contains all 24 hourly keys. When a currency filter is supplied, its entry is returned with zero values even without activity. Without a currency filter, currencies with no current or previous activity are absent. An unsupported or empty finance/loyalty metric is never inferred from sales.

| Route | PlatformAdmin | Owner/Admin | Manager | Cashier |
|---|---|---|---|---|
| GET `/organizations/{id}/reports/sales?from&to&groupBy&storeId&registerId&cashierId` | read | ✓ | pinned to selected store | 403 |
| GET `/organizations/{id}/reports/sales/export` (text/csv) | read | ✓ | pinned | 403 |
| GET `/organizations/{id}/reports/top-products?from&to&limit` | read | ✓ | pinned | 403 |
| GET `/stores/{id}/summary` | read | ✓ | selected store | 403 |
| GET `/platform/summary` | ✓ only | 403 | 403 | 403 |

`from` is inclusive and `to` exclusive, covering at most 366 days. `groupBy` is `day|hour` (UTC buckets), `store`, `register`, `cashier` or `category`. Rows and totals are always per currency, with no cross-currency sums. A sales row has the shape `{key,label,currency,transactionCount,totalCents,subtotalCents,taxCents,cashCents,cardCents,averageBasketCents}`. CSV cells are protected against formula injection.

## Customers (2026-12-15)

| Route | PlatformAdmin | Owner/Admin | Manager | Cashier |
|---|---|---|---|---|
| GET `/organizations/{id}/customers?searchString=` (name or phone) | any organization | ✓ | selected store's organization | assigned register |
| POST `/organizations/{id}/customers` | any existing organization (404 if missing) | ✓ | ✓ | ✓ |
| GET `/customers/{id}` | any organization | ✓ | ✓ | ✓ |
| PUT `/customers/{id}` `{expectedRevision, name, phone, email, notes}` | customer's organization | ✓ | ✓ | 403 |
| DELETE `/customers/{id}` body `{expectedRevision}` (soft delete) | 403 | ✓ | ✓ | 403 |

```json
POST /organizations/{org}/customers  {"name":"Ana Ruiz","phone":"+1 555-0100","email":"Ana@Example.com","notes":""}
→ {"id":"…","organizationId":"…","name":"Ana Ruiz","phone":"+1 555-0100","email":"ana@example.com","notes":"","revision":1,"createdAt":"…","updatedAt":"…"}
```

- `name` is 1–160 characters. `phone` matches `^\+?[0-9][0-9 ()-]{4,19}$` and is unique among the organization's non-deleted customers (409). `email` is validated and lowercased. `notes` is at most 1000 characters.
- A deleted customer is hidden and returns 404, and the phone number becomes reusable.
- Audit events record IDs only, never personal data. A PlatformAdmin write is audited with the platform actor and the **target** organization. Platform does not impersonate, change claims or need a selected store.
- Quotes and drafts accept an optional `customerId` (400 if it isn't an active customer of the organization). The draft snapshots `customerName`, so completed sales and receipts keep the name after the customer is edited or deleted.

## Discounts at checkout (2026-12-15)

A discount configuration now has an `active` lifecycle state. Only `active` discounts execute. `configured` remains a reviewed state that never executes. Editing a discount returns it to `draft`.

- **Who can activate:** activation is `POST /discounts/{id}/lifecycle {"state":"active"}`, from `configured` or `paused`, by PlatformAdmin (the existing discount-management persona).
- **What can be activated:** `percentage`, `fixed-item`, `fixed-cart`, `special-price` and `threshold`, with method `automatic`, `coupon` or `manual`, audience `everyone`, combination `exclusive` or `best`, channel `both` or `pos`, and no `reward` target or total/per-customer usage limits. Anything else returns 409 listing the blockers.
- **Readiness:** `readiness.executable` is true only when the discount is active, and `blockers` includes `not-active` otherwise.

Rules honoured at checkout:
- qualifying targets and their exclusions;
- global product exclusions;
- store list, channel, start and end time, and weekdays and daily window in the discount's time zone;
- minimum spend and minimum quantity (`excludedItemsCountForMinimum`);
- maximum saving;
- applications per sale (highest-priced units first);
- currency, which must equal the sale currency.

One configured discount applies per sale. An explicit `couponCode` (case-insensitive) or `discountId` (manual method) takes precedence, and an explicit choice that doesn't apply returns 400. Otherwise the best automatic saving applies, with ties broken by higher `combination.priority`.

**Manual cashier discount.** `manualDiscount: {amountCents | basisPoints, reason, approvalId?}` on quote and save, for Cashier only.
- It applies after the configured discount and can't exceed the remaining amount.
- If its share of the gross is above the organization's `cashierManualDiscountLimitBasisPoints` (default 0, so every manual discount needs approval), it requires `approvalId` (403 without it).

| Route | PlatformAdmin | Owner/Admin | Manager | Cashier |
|---|---|---|---|---|
| GET `/organizations/{id}/discount-settings` | read | ✓ | 403 | 403 |
| PUT `/organizations/{id}/discount-settings` `{cashierManualDiscountLimitBasisPoints, expectedRevision}` | 403 | ✓ | 403 | 403 |
| POST `/drafts/{draftId}/discount-approvals` `{registerId, maxBasisPoints, reason}` | 403 | ✓ | selected store | 403 |

An approval is bound to one draft and one register, is valid for 15 minutes, and is consumed when the sale completes.

```json
POST /drafts/{id}/quote {"registerId":"…","currency":"PKR","expectedRevision":0,"lines":[{"productId":"…","quantity":2}],
  "couponCode":"save10","manualDiscount":{"amountCents":25,"reason":"Damaged box","approvalId":"…"}}
→ {…,"subtotalCents":125,"totalCents":125,"discountCents":125,
   "discounts":[{"discountId":"…","discountRevision":3,"name":"Save 10","source":"coupon","amountCents":100,"reason":null},
                {"discountId":null,"discountRevision":null,"name":"Manual discount","source":"cashier","amountCents":25,"reason":"Damaged box"}]}
```

- **Tax.** Discounts reduce the taxable amount before tax is calculated.
- **Quote required.** Any discount requires a current quote to save (409 otherwise), and the quote fingerprint covers the applied discounts.
- **Persistence.** `DraftView` and `ReceiptView` gain `discountCents` and `discounts[]`. Applied discounts are stored as `CheckoutDraftDiscount` snapshots, which are immutable once the sale completes.
- **Re-checks at completion.** If an applied discount is no longer active at the same revision, or an approval has expired, completion returns 409 and asks for a new quote.

Errors: 400 (unknown or inapplicable coupon or discount, coupon and discountId together, invalid manual amount or reason, foreign approval), 401, 403 (above the limit without approval or beyond the approved limit, wrong persona), 404, 409 (missing quote, stale fingerprint, discount changed or ended, approval expired or used, stale settings revision).

## Product duplicate check (2026-12-15)

GET `/organizations/{id}/products/duplicates?name=&sku=&barcode=` (at least one parameter) runs the same checks as product creation. Personas: PlatformAdmin read, Owner/Admin, Manager (selected store), Cashier (assigned register).

```json
{"exact":[{"id":"…","name":"Coffee","sku":"COF","barcode":null,"mergedIntoId":null}],"similar":[],"blocksCreate":true}
```

An exact SKU, barcode or normalized-name match makes `POST /products` return 409. Similar matches must be listed in `confirmedSimilarIds`.

**Thrive sync is not implemented.** `POST /organizations/{org}/catalog/sync`, `GET …/catalog/sync-runs` and job-driven `syncStatus` transitions need a Thrive API contract, credentials and a client, and none of them exist in this repository. The project handover also excludes Thrive. No placeholder job was added. `syncStatus` keeps its current meaning until the integration is specified.

## Organization audit events (2026-12-15)

GET `/organizations/{id}/audit-events?from&to&storeId&actorId&entityId&action&currentPage&pageSize`, newest first.

| PlatformAdmin | Owner/Admin | Manager | Cashier |
|---|---|---|---|
| read | whole organization | selected store's events only (another `storeId` returns 403) | 403 |

```json
{"items":[{"id":"…","action":"Alpha.Stock.Adjusted","entityId":"…","storeId":"…","actorId":"…","actorName":"Morgan","reason":"received","createdAt":"…"}],
 "totalCount":1,"currentPage":1,"pageSize":20}
```

`action` is a dotted prefix (`^[A-Za-z][A-Za-z.]{0,99}$`, otherwise 400). `from` must be before `to`. Events carry identifiers and short reasons only. Credentials, tokens, operation payloads and customer personal data are never written to audit events, so nothing needs redacting at read time.

## Migrations for the 2026-12-15 groups

All are additive. Each has an idempotent script in `UnifiedPOS.Infrastructure/Databases/Migrations/`:
- `AlphaShiftsAndReceipts`
- `AlphaStockDevicesReporting`
- `AlphaCustomers`: adds customer email, notes, revision and soft delete; draft `CustomerId` and `CustomerName`.
- `AlphaCheckoutDiscounts`: adds `CheckoutDraftDiscount`, `DiscountApproval`, `CheckoutDraft.DiscountCents` and the organization manual-discount limit. It also recreates the discount state checks so they include `active`.

## Dashboard reporting, refunds, cost and targets (2026-12-16)

Conventions for everything below:
- Base path `/api/v1/alpha`; results use the usual envelope and errors are ProblemDetails.
- Amounts are integer minor units and rates are basis points. Currencies are never mixed: every row, total and overview carries one currency.
- Ranges are `from` (inclusive) to `to` (exclusive), as ISO instants, at most 366 days. A longer or inverted range returns 400. An empty range returns zeros and `[]`, never 404.
- Roles: Owner/Admin see the whole organization. A Manager is pinned to the selected store, and asking for another store returns 403. PlatformAdmin is read-only. Cashier gets 403 on every report.
- Unknown values are `null`, never an assumed zero.
- Reads need no Idempotency-Key. Every mutation needs `Idempotency-Key`, `expectedRevision` and writes an audit event.

### Sales report additions (`GET /organizations/{org}/reports/sales` and `/export`)
Rows and totals gain:
- `discountCents` and `discountedSalesCount`.
- `costCents` and `grossMarginCents` (subtotal minus cost). Both are `null` when any line in the bucket has no cost.
- `costCoverageBasisPoints`: the share of lines that have a cost.
- `refundCents`, `refundCount`, `voidCount` and `netSalesCents` (total minus refunds).
- `averageCheckoutSeconds`: from draft creation to completion.
- `activeRegisterMinutes`: for `groupBy=hour|register` only, built from heartbeat intervals.

The response states `timeZoneId`. Day and hour buckets use the store zone when the report is pinned to one store, and UTC otherwise. The CSV adds the same columns plus `key=total` rows.

### Product cost
- `PUT /products/{id}` accepts `costCents` or `clearCost` (sending both returns 400; omitting both keeps the cost).
- Changing the cost requires Owner/Admin (otherwise 403) and is audited as `Alpha.Product.CostChanged`.
- Cashiers never see `costCents`.
- The unit cost is snapshotted on each line when a sale completes. A cost in a different currency counts as missing.

### Refunds and voids
- A successful `POST /drafts/{id}/complete` returns `receiptNumber` in the completed sale. Fetch `GET /sales/{id}/receipt` to display or print that number for the customer. Receipt numbers are unique within a store, so the store ID is also required when looking up a refund.
- `GET /stores/{storeId}/receipts/{receiptNumber}/refundable` returns refundable quantities and revision for a completed sale in the authorized store. Cashiers are limited to their assigned store; managers to their selected store.
- `POST /stores/{storeId}/receipts/{receiptNumber}/refunds` records a direct cashier refund in the assigned store, using the same body as `POST /sales/{id}/refunds` and an `Idempotency-Key`. Customer information is not required. Approval requests are not yet implemented.
- `GET /sales/{id}/refunds` returns refundable quantities and the revision.
- `POST /sales/{id}/refunds` takes `{lines[{lineId,quantity}], reason, method, expectedRevision}`, where `expectedRevision` is the number of refunds so far.
- `POST /sales/{id}/void` reverses a sale that has no refunds.
- Both are for Owner/Admin and selected-store Managers. They do not update local stock; they use the store receipt counter and are audited as `Alpha.Sale.Refunded` and `Alpha.Sale.Voided`. Cash refunds do not require or affect a drawer or shift. The optional `registerId` is retained for compatibility and ignored. Thrive quantity synchronization is not yet implemented.
- `GET /refunds/{id}/receipt` returns the refund receipt.

### `GET /organizations/{org}/reports/discounts?from&to&storeId`
Returns:
- `rows`: discountId, name, source, currency, uses, amountCents.
- `totals`: per currency.
- `manualApprovals`: manager approvals created in the range.

### Targets
- `GET /organizations/{org}/targets?period&periodStart&storeId&currency`: at most 500. A Manager sees only the selected store's targets.
- `PUT /organizations/{org}/targets` with `{period: month|year, periodStart, storeId?, currency, targetCents, expectedRevision}`:
  - Owner/Admin only.
  - `expectedRevision` 0 creates the target. A stale revision returns 409.
  - `periodStart` must be the first day of the month or year (otherwise 400).
  - Audited as `Alpha.Target.Saved`.
- `GET /organizations/{org}/reports/target?period&periodStart&storeId&currency` returns `{actualCents, targetCents|null, projectedCents, elapsedBasisPoints, attainmentBasisPoints, projectedAttainmentBasisPoints, method: "linear-run-rate"}`.
  - `actualCents` is net sales from the period start to now.
  - `projectedCents = actualCents × 10000 / elapsedBasisPoints`. A finished period projects its actual amount.
  - The period runs in the store zone (UTC organization-wide). It defaults to the current month in the organization currency.

### `GET /organizations/{org}/reports/overview?period=today|week|month|year&storeId&currency`
- Covers a single currency (the organization currency by default).
- Returns `netSalesCents`, `transactions` and `averageBasketCents`, each as `{current, previous, changeBasisPoints|null}`.
- `series`: 24 hours, 7 days, the days of the month, or 12 months, each with current and previous values.
- `hourly[24]`: net per local hour.
- `categories`: the top 5 by gross plus "Other". Each also has `previousAmountCents` and `changeBasisPoints|null` (see Sales analytics additions).
- `storeRanking`: up to 50 stores, empty for a Manager. Each has netSalesCents, transactions, averageBasketCents and growthBasisPoints.
- Also `generatedAt`, the bounds of both periods, and `timeZoneId`.

The current period runs from its local start to now. The previous period is the same length immediately before it. "today" instead compares with the same weekday one week earlier, up to the same time of day. Weeks start on Monday.

### `GET /organizations/{org}/reports/customers?from&to&storeId`
Returns:
- `identifiedSalesCount` and `anonymousSalesCount`.
- `newCustomers`: the first completed purchase in the organization falls inside the range.
- `returningCustomers`.
- `topCustomers`: the top 10 per currency, as id, name, salesCount and amountCents.

Only the sale's snapshot name is returned. Phone and email never appear.

### `GET /organizations/{org}/exceptions?status=open&storeId&days=7`
Read-only, derived from existing records, newest first, up to 100 per kind:
- `discount-approval`: unused, unexpired approvals.
- `refund` and `void`: from the last `days` days.
- `stock-adjustment`: manual movements with no sale.
- `cash-variance`: closed shifts with a non-zero variance.
- `day-close`: shifts open longer than 24 hours.

Each item has kind, id, title, detail, storeId, amountCents, currency, createdAt and entityId.

### `GET /stores/{id}/health`
- Lists each register with `online` (heartbeat within 2 minutes), `lastSeenAt` and its device labels.
- Includes `lastSaleAt` and `openShifts`.
- `integrations`: `thrive-catalog-sync` reports `not-integrated`.
- Cashier gets 403. A Manager may only ask for the selected store.

### Store summary
`GET /stores/{id}/summary` is verified against SQL Server. The earlier 500 came from report query translation, now fixed. An unknown time zone falls back to UTC.

### Discount reads
- `GET /organizations/{org}/discounts` (the summary directory) is now readable by Owner/Admin/Manager as well as PlatformAdmin.
- `GET /registers/{id}/discounts/manual` lists the active manual-method discounts the register's store can apply now, in the organization currency, as `{id, name, revision, type, basisPoints?, amountMinor?, currency}`.
  - For the assigned Cashier, the selected-store Manager, and Owner/Admin.
  - Checkout still re-validates every selection.

### Migration
`20261216…_AlphaReportingRefundsTargets` adds:
- `Product.CostCents`.
- Line and draft cost and timing snapshots.
- `AlphaRefund` / `AlphaRefundLine`, `RevenueTarget` and `RegisterOnlineInterval`.
- A widened stock-movement constraint for `refund` and `void`.

The change is additive. The idempotent script is checked in next to the migration.

## Sales analytics additions (2026-12-16)

These fields are additive. Every existing field, role rule and per-currency separation is unchanged. Rows and totals are still per currency, and no figure sums across currencies. Manager store pinning and PlatformAdmin read-only access apply to every new field, because each one is computed from the same scope as the report.

### Split, untendered and units on sales report rows
Endpoints: `GET /organizations/{org}/reports/sales` (+ `/export`) and `GET /platform/reports/sales` (+ `/export`). Every row and total, for every `groupBy`, gains:

| Field | Type | Meaning |
|---|---|---|
| `splitTenderCount` | int | Completed sales with at least one `cash` **and** at least one `card-external` tender. |
| `splitTenderCents` | long | Sum of `totalCents` of those sales. |
| `untenderedCount` | int | Completed sales with `tenders: []` (`paymentStatus: "not-processed"`, for example sales completed before tender recording). |
| `untenderedCents` | long | Sum of `totalCents` of those sales. |
| `unitCount` | long | Sum of line quantities on completed sales in the bucket, before refunds. |

- `cashCents` and `cardCents` are unchanged. A split sale still adds its cash part to `cashCents` and its card part to `cardCents`. An untendered sale still contributes its planned split.
- For `groupBy=category`, a sale counts once in each category it has lines in, with its whole `totalCents`, the same way `transactionCount` works there. `unitCount` counts only that category's lines.
- Refunds and voids never change `unitCount`. They appear in `refundCents`, `refundCount` and `voidCount` as before.
- Both CSV exports add the columns `splitTenderCount, splitTenderCents, untenderedCount, untenderedCents, unitCount`, in that order, after the existing columns.

### Peak hour (`groupBy=store|register|cashier`)
Rows gain:

| Field | Type | Meaning |
|---|---|---|
| `peakHour` | int 0–23 \| null | The local hour of day with the highest net sales across the range. |
| `peakHourNetSalesCents` | long \| null | Net sales (completed totals minus refunds and voids) in that hour of day, summed across every day in the range. |

- Each sale and refund is placed in the local hour of **its own store's** time zone. A cashier who works in stores in two zones is therefore measured in each store's local time. Refunds use the hour they happened in.
- Only hours with activity compete. Ties go to the earliest hour.
- Both fields are `null` when the row has no completed sale in the range, on every `totals` entry, and for `groupBy=day|hour|category`.
- In the platform report, rows are already split by organization and store, so the peak is computed per row.
- The CSV exports do not include peak-hour columns.

### Category growth in the overview
Endpoints: `GET /organizations/{org}/reports/overview` and `GET /platform/activity`. Each `categories[]` item gains:

| Field | Type | Meaning |
|---|---|---|
| `previousAmountCents` | long | The same category's gross (pre-discount, pre-tax line amounts) over the response's existing `previousFrom`–`previousTo` bounds, in the same currency. |
| `changeBasisPoints` | int \| null | `(amountCents − previousAmountCents) × 10000 / previousAmountCents`. `null` when `previousAmountCents` is 0. |

- Selection is unchanged: the top 5 by current-period gross, plus "Other".
- For "Other", `previousAmountCents` is the previous-period gross of every category not listed by id, including categories that sold only in the previous period.

### Not built: scheduled reports
`/organizations/{org}/report-schedules` is not implemented. It is waiting for product-owner confirmation of scope and a decision on the delivery channel.
