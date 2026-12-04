# Frontend alpha integration handover

PlatformAdmin organization deletion (`DELETE /api/v1/alpha/records/organization/{id}`) permanently removes the organization and all its tenant records, including completed sales/checkouts, refunds, stock, users, sessions, assignments, store image files, audits, operations, and outbox messages. The cleanup is atomic and supports idempotent retries. Organizations containing PlatformAdmin accounts return 409. A deletion audit is retained in the acting platform administrator’s organization. Store/register/user/product deletion dependency restrictions remain unchanged.


The backend implementation is ready for integration testing, not a claim that the current frontend is connected. No frontend source or local fixtures were changed. Read `ALPHA_API.md` for exact request/response validation and `ALPHA_API_AUDIT.md` for rollout and intentional authorization changes.

## Sources inspected

Frontend `AGENTS.md`; `src/app` persona routes; `features/api/{routes,types,client}.ts` and `api/server/{backend,session}.ts`; platform types, snapshot/mutate operations and access utilities; store-workspace types/operations; product types, creation/deletion operations and name matching; draft checkout types, actions, amounts/statistics and autosave hook. Current persona screens use the server JSON adapter through `/api/local-platform`. Existing `/api/backend/[...path]` and auth handlers support the older backend surface, but `features/api/routes.ts` does not yet allow alpha routes.

All endpoint abbreviations in the table start `/api/v1/alpha`, except explicitly named auth paths. Every mutation requires an Idempotency-Key UUID. All business operations require the existing server-managed bearer session, forwarded only by the frontend server. Keep browser-origin/CSRF checks and secure HttpOnly cookie handling in that server proxy. Do not migrate local credentials or tokens into browser storage.

## Operation mapping

| Frontend source/operation or screen | Endpoint / schema | Persona and error handling |
|---|---|---|
| Login screen / server auth login | POST `/api/v1/auth/login`; LoginRequest -> TokenResponse envelope | Password session for all roles. Map numeric/claim roles as documented; 401 invalid credentials, 429 rate limit. |
| Session load / refresh / sign out | GET `/context`; POST `/api/v1/auth/refresh` with refreshToken; POST `/api/v1/auth/logout` | Keep auth tokens in server-only cookies. Refresh rotates secret; logout revokes session. 401 requires login. |
| `snapshot` / `usePlatform` | Compose paginated organizations, stores, accounts, registers, products, drafts and completed-sales reads for the current authorized context | There is no unbounded whole-database snapshot endpoint. Fetch the directories needed by the route, bounded quick links, and real totalCount/activity values. Do not fabricate absent modules/counts. |
| Platform `/organizations`, `create-organization` | GET/POST `/organizations`; OrganizationInput/View | Platform only for create; supply explicit default currency (frontend previously had no organization currency). 400/409 errors. |
| Organization detail and organization-admin directory, `assign-org-admin` | GET `/records/organization/{id}`; GET/POST `/organizations/{org}/accounts`; AccountInput role=1 | Platform creates organization admins. Filter account role=1 on loaded directory pages when displaying administrators; fetch full paginated directory for full lists. Never expose credentials. |
| Org/platform organization stores and `/stores`, `create-store` | GET `/organizations/{org}/stores`; GET `/records/store/{id}`; POST/PUT `/organizations/{org}/stores[/{id}]`; LocationRequest/StoreView | Org admin writes own stores; Platform manages target organization stores. Map timeZone -> timeZoneId. Preserve structured address fields. Map taxSettings/receiptSettings to inert taxSettingsNotes/receiptSettingsNotes, not live tax/receipt settings. Set isActive explicitly. |
| `/administrators`, org store administrators, `create-store-admin` | GET `/organizations/{org}/accounts`; POST same path with AccountInput role=2 | Platform creates target-organization store admins; organization admin creates own store admins; storeIds supports many assigned stores. Username/password/name validation is server-enforced; production creation requires 9–128 character passwords (local frontend previously accepted 8). |
| `update-store-access` | PUT `/accounts/{user}/assignments`; `{storeIds,registerIds:[]}` -> AccountView | Platform for target tenant roles 0–3; organization admin for own Manager/Cashier. Existing assignments come back in AccountView. Assignment replacement revokes target sessions; removed store access takes effect immediately. |
| `/my-stores`, `/select-store`, header Switch store | GET `/context`, GET `/organizations/{org}/stores`; POST `/selected-store` with `{storeId}` | Manager must explicitly select an active assigned store. Selection belongs to server session. 403 select/assignment mismatch; 401 after session revocation. Do not reuse a previously saved local selectedStoreId as authority. |
| Store overview `/workspace/{store}` and organization store detail | GET `/records/store/{id}`, directory totalCount values and `/organizations/{org}/activity?storeId=...` | Platform/org admins inspect; Manager selected store; cashier own store. Activity separates draft/completed and currencies. No pricing/stock readiness is inferred. |
| Register directory/detail and `create-register` | GET `/organizations/{org}/stores/{store}/registers`, GET `/records/register/{id}`; POST `/stores/{store}/registers`; RegisterView | Platform manages target store; Owner/Admin manage own stores; selected-store Manager writes; cashier sees only own assigned registers. If create form includes cashierIds, create register first, then PUT register cashiers with a distinct idempotency key. A failed assignment does not undo register creation; show that state and allow retry. |
| `assign-register-cashiers` | PUT `/stores/{store}/registers/{register}/cashiers`; RegisterCashiersInput | Atomic replacement, multiple cashiers supported. Infer current membership from scoped AccountView.registerIds, never from a single cashier field on RegisterView. Other register memberships remain intact. 400 foreign-store cashier; 403 selection; 409 bounded batch/dependency conflict. |
| Cashier directory, `create-cashier` | GET `/organizations/{org}/accounts?storeId=...`; POST same path with AccountInput role=3, one storeId and registerIds | Platform, own-organization Owner/Admin or selected-store Manager for writes. Preserve name separately from username. Cashiers can have many registers in this store. Organization admins can create/delete eligible cashiers and replace their assignments in their own organization. |
| `assign-cashier-registers` | PUT `/accounts/{cashier}/assignments`; `{storeIds:[store],registerIds:[...]}` | Platform target cashier, own-organization Owner/Admin or selected-store Manager. Atomic assignment replacement, revokes sessions. No need to select an exclusive legacy shift/register session for alpha checkout. |
| `delete`, `delete-register`, `delete-cashier` | DELETE `/records/{organization|store|register|user}/{id}` | Same persona ownership as creation. Keep existing frontend confirmation. Dependency conflict is 409; never hide it as successful deletion. Unused account deletion removes auth sessions/assignments explicitly; historical sales/drafts/shifts block it. |
| Pending/Synced store routes and shared cashier catalog | GET `/organizations/{org}/products?status=pending|synced[&storeId=origin]`; ProductView | Store route supplies storeId to filter origin; cashier shared catalog omits it and fetches both statuses if needed. Product origin does not limit shared organization visibility. Store manager still needs selected-store context. No manual Mark synced action. |
| Product details `/workspace/{store}/products/{product}` | GET `/products/{id}` | Same shared organization visibility, origin determines deletion rights. Legacy products can have null storeId; show unresolved provenance rather than inventing a store. |
| `create-product` | POST `/products`; ProductInput without registerId | Platform target store, own-organization Owner/Admin or selected originating-store Manager. Response always Pending. Category is required backend metadata; map text directly. No price or stock is accepted by this metadata contract. |
| `create-cashier-product` | POST `/products`; ProductInput with assigned registerId/storeId and barcode | Cashier quick-add is also Pending. Preserve current cart while this independent request runs. 409 similarProducts must be shown and explicitly confirmed by IDs; exact duplicate names/codes cannot be confirmed away. |
| `delete-product` | DELETE `/products/{id}` | Platform target product, own-organization Owner/Admin or selected originating-store Manager, Pending only. References from drafts/completed sales/legacy inventory block with 409; no historical lines are cascaded. |
| `lookup-catalog-product` / keyboard and camera scanners | GET `/registers/{register}/lookup/{code}` | Assigned cashier register. Use returned product ID, do not replace/reset cart. 404 opens quick-add; 409 means ambiguous existing codes require catalog review. |
| Initiate checkout / `save-checkout-draft` | Generate UUID, POST `/drafts/{id}/quote`, review totals, then PUT `/drafts/{id}` with DraftInput expectedRevision=0 | Cashier, assigned register. Backend derives identity/store and calculates total. Keep returned revision with draft state; backend already validates allocations. |
| Autosave / `/cashier/drafts/{draft}` resume | GET `/drafts/{id}`, PUT same with latest expectedRevision | Resume is a read, never implicit completion. Serialize/debounce saves and wait for pending save before completing. Retain current unsaved edits on failure. 409 requires explicit reconciliation, not blind overwrite. |
| `delete-checkout-draft` | DELETE `/drafts/{id}` with JSON RevisionInput | Owner cashier or selected-store Manager, unfinished only. Deletion tombstone prevents a delayed original create from resurrecting it. |
| `complete-checkout` | Flush/await save, POST `/drafts/{id}/complete` with RevisionInput | Explicit action only. Reuse operation key on transport retry; completed ID also prevents duplicate completion. Render not-processed and local-entered-price-estimate; do not show gateway success. |
| `/cashier/drafts`, `/cashier/sales`, `/activity` | GET `/organizations/{org}/drafts`, `/completed-sales`, `/activity`, optionally storeId | Persona scope applied to both details and totals. Drafts never include completed records. Store managers see selected store, cashiers own records on current assigned registers, org admins own org, Platform any specified org. Aggregate each currency separately; platform global view may request each org's summaries, never merge currency amounts. |
| Existing backend catalog-review screen | Existing `/api/v1/catalog/review-queue` and `/catalog/products/{id}/review` | Manager review remains separate from Pending/Synced. Approved products remain Pending until an authoritative integration sets SyncedOn. |
| Platform historical relationships | GET `/organizations/{org}/inspection/{kind}[?id=...]` | Platform-only safe, paginated inspection of existing legacy records. No new customer/refund/shift/payment UI or operational capability is required for alpha integration. |

## Frontend contract updates needed in a separate change

1. Extend the backend proxy allowlist for these exact routes/methods, including DELETE with body and selected-store POST. Keep origin checks/no-store behavior. Route authenticated business operations to this backend instead of local-platform mutation adapters.
2. Extend API role types with PlatformAdmin and map 0/1 -> org-admin, 2 -> store-admin, 3 -> cashier, 4 -> platform-admin. Use name from AccountView and userName -> local username; storeIds/registerIds already match alpha.
3. Add revision, calculationBasis and paymentStatus to draft state. Adapt completedAt=null (unfinished) to the optional local field if needed. Never accept a client organizationId/cashierId as ownership authority. Use UUID IDs rather than fixture IDs; do not import fixtures as operational sales.
4. Use backend ProductView and StoreView mappings above. Existing local product category is optional in its validator, but the backend category is required by its established catalog model. Prompt for a category instead of silently assigning business classification.
5. Preserve the existing persona landing routes and linked inspection pages. Server 403/401 responses are authoritative even if local UI permissions or stale assignments appear to allow an action. Use the explicit role/action matrix below; Platform administrative controls are now enabled while financial inspection stays read-only.
6. Read totals from backend activity; obtain scoped record counts from directories' totalCount. Do not count only the first page or aggregate draft and completed amounts together.
7. Do not connect legacy `/carts`, `/sales/.../payments`, tax, inventory, receipts, refunds, customers, shifts or offline replay to the alpha local-completion button.

## Unresolved product decisions

- Which catalog integration is authoritative, what establishes synchronization success, and what external IDs/version/conflict rules it owns. No manual synced transition exists.
- Authoritative pricing source, multi-currency price lists, discount/tax jurisdiction rules, and whether/when entered-price estimates become legally authoritative sales.
- Inventory integration: reservation versus decrement timing, stock availability/negative stock policy and failure/compensation contract for local completion. Existing legacy stock/checkout support is audited but not connected.
- Receipt issuance, numbering, fiscal requirements, delivery and reprint contracts. A local completion is not a fiscal receipt.
- Provenance and duplicate reconciliation for old products with no trustworthy originating store or colliding normalized names. No automatic merge, deletion or fake synchronized state is applied.
- Retention/purge rules for deleted-draft tombstones, authentication history, idempotency records and audit records. Retention must not permit delayed writes to recreate deleted carts or break completion history. Historical business dependencies intentionally block physical deletion.

These decisions do not block the implemented local alpha workflow. Gateway processing, offline financial replay, loyalty/customers, refunds and shifts are outside new alpha work.


## Store tax integration (2026-12-02)

The executable contract, examples, rounding rule, errors and rollout steps are in
[ALPHA_API.md, Store taxation and server quotes](ALPHA_API.md#store-taxation-and-server-quotes).

- Org-admin store create/edit: submit taxEnabled, integer taxRateBasisPoints and
  numeric taxMode (0 Exclusive, 1 Inclusive) together. Show On/Off, percentage
  formatted from basis points, and inclusive/exclusive selection. Validate
  0–10000 bps; 1800=18%, 125=1.25%. Do not parse taxSettingsNotes. Default new stores
  Off. Omitting the entire group on update preserves current settings.
- Store list/detail now returns those settings and taxConfigurationRevision.
  Platform can configure target-organization tax settings; store-admin/cashier cannot edit them.
- Add POST `/api/v1/alpha/drafts/{id}/quote` to the authenticated server proxy
  allowlist. It requires the usual Idempotency-Key. QuoteInput is registerId,
  currency, expectedRevision and lines, with no allocation or client tax values.
- Keep quoteId/expiresAt with the exact draft inputs. Render server subtotalCents,
  taxAmountCents and totalCents; show taxEnabled, taxRateBasisPoints and taxMode.
  Inclusive entered prices contain tax; Exclusive entered prices do not. Avoid
  frontend recalculation or per-line tax rounding.
- Allocate cash/card to the quote's total; save quoteId with DraftInput and await
  returned revision before Complete. Every new save revision or edited input
  requires a new quote. Do not autosave an unreviewed tax change. Quotes do not
  create drafts or complete sales.
- On tax-setting-change/stale/expired-quote 409, preserve cart input, reload draft,
  request a quote with a new key, show new totals, ask cashier to review/update
  allocation, then save and explicitly complete. Do not retry blindly or mark
  sale completed on a save/quote/read. Same-key retries are historical snapshots.
- Draft and completed-sale views add subtotalCents, taxAmountCents, taxEnabled,
  taxRateBasisPoints, taxMode and appliedTaxConfigurationRevision. History uses
  these persisted snapshots, never current store settings. Continue displaying
  not-processed payment status and local-entered-price-estimate basis.
- Coordinate deployment: apply AlphaStoreTax migration, deploy backend and this
  frontend flow, then allow administrators to turn taxes on. Old clients remain
  compatible only with untouched Off stores; configured stores require quotes.
- Existing alpha totals migrate unchanged with zero tax, including completed
  sales. No database reset, data import, inventory update, payment processing or
  fiscal receipt behavior is part of this rollout.

## Store location images and Maps link

Backend contracts are implemented; no frontend code was changed in this task.
The complete endpoint table, JSON/multipart examples, metadata schema, retry
semantics, validation errors and deployment requirements are in
[Store location media and Google Maps](ALPHA_API.md#store-location-media-and-google-maps).

- Extend LocationRequest with optional `googleMapsUrl`; extend StoreView with
  `googleMapsUrl: string | null` and `locationImages: StoreImageView[]`. Render
  images by `displayOrder`; use stable `id` values for keys and deletion.
  StoreImageView fields are `id, displayOrder, fileName, contentType, sizeBytes,
  width, height, createdAt, url`. `url` is a protected relative API URL.
- Creation remains POST JSON `/api/v1/alpha/organizations/{org}/stores`.
  First recover a successful store ID (same create key on retry), then POST
  multipart `/api/v1/alpha/organizations/{org}/stores/{store}/location-images`
  with repeated `files` parts and a separate upload key. A batch succeeds
  atomically; a failed batch leaves the created store and existing media intact.
  Retain input bytes and key for retry; do not recreate the store. Refresh detail
  after retries; historical upload replay can include subsequently deleted IDs.
- PUT JSON `/api/v1/alpha/organizations/{org}/stores/{store}/google-maps`
  accepts `{googleMapsUrl:"https://maps.app.goo.gl/AbC123"}`; null clears it.
  The existing full store PUT also accepts the link; omitted/null preserves it
  there, empty string clears it. DELETE
  `/api/v1/alpha/organizations/{org}/stores/{store}/location-images/{image}`
  takes no body, uses a separate key and is successful if already absent.
- All writes require UUID `Idempotency-Key` and server-held bearer session.
  Platform can edit media across organizations; Owner/Admin can edit their own
  organization media. Managers/cashiers see media within existing store scopes. GET list/detail
  includes metadata for all authorized personas. GET
  `/api/v1/alpha/stores/{store}/location-images/{image}` returns authenticated
  binary data; proxy it through the server-held bearer session with no-store
  headers. Do not use public image URLs or put bearer tokens in an `<img>` URL.
- Limit selection to eight images per store, 1–8 per batch, JPEG/PNG only,
  5 MiB input per file, 8192 maximum pixels per side, 16 megapixels total;
  server content validation is authoritative. Stored images are sanitized and
  may differ from originals. Slots 0–7 remain stable after deletion; new uploads
  fill vacant slots. No reorder operation is provided.
- Accept only supported HTTPS Maps links: google.com/maps, www.google.com/maps,
  maps.google.com, maps.app.goo.gl/token, goo.gl/maps/token (maximum 2048 chars).
  Tokens are alphanumeric; no credentials, fragments or custom ports. Backend
  never fetches these links. Open them as links with appropriate external-link
  handling, rather than treating them as trusted embedded HTML.
- Handle ProblemDetails 400/401/403/404/409/500 and transport-level 413. A reused
  key with changed ordered file bytes or scope returns 409. Filename, MIME and
  boundary do not affect upload identity. Preserve the form on failures and
  distinguish saved store state from failed upload state. Do not report image
  upload success based on the earlier store response.
- Deploy additive migration `20261202155533_AlphaStoreLocationMedia` first.
  Binary files use transactional database storage through the existing secure
  connection; budget storage/backups (up to 40 MiB/store), configure proxy request
  limits for 43 MiB multipart bodies and writable private ASP.NET temp storage.
  Release builds additionally require a valid protected Six Labors license for
  ImageSharp. On subsequent explicit authorization, this migration and its pending tax
  prerequisite were applied to the configured API development database, with
  no pending migrations afterward. Other environments require separate rollout. Run the
  disposable-SQL-Server tests before rollout. No product approval,
  synchronization, checkout or payment integration changes are required.

## PlatformAdmin administration extension

PlatformAdmin (role 4) can now administer target organizations without changing
its identity or selecting/being assigned a store. This supersedes the earlier
platform read-only administrative policy. The full current
[role/action matrix, target rules and examples](ALPHA_API.md#platformadmin-administrative-permissions)
is authoritative. No frontend source was changed in this backend task.

Enable platform controls for organization create/update, store create/update/
delete, tax/Maps/image configuration, register create/update/delete, tenant
account creation/deletion, store/register assignments, product creation, pending
review approval/rejection and eligible Pending product deletion. Keep existing
confirmation dialogs and dependency-error presentation. Owner/Admin now also receive register/cashier administration within their own organization, without selected-store context; see the hierarchy extension below.

All paths in this table start `/api/v1/alpha`, except the explicitly fully named
catalog review paths. Writes use the server-held bearer session and a separate
UUID Idempotency-Key per logical operation; JSON examples use
`Content-Type: application/json`. Responses are HTTP 200 envelopes with `data`
as listed. Existing complete schemas/limits remain in ALPHA_API.md.

| Action / exact method and path | Request body | `data` |
|---|---|---|
| POST `/organizations` | `{"name":"Tenant A","currency":"PKR"}` | `{id,name,currency}` |
| PUT `/organizations/{org}` | `{"name":"Renamed","currency":"PKR"}` | OrganizationView; no currency conversion |
| POST `/organizations/{org}/stores` | `{"name":"Central","address":"Road","timeZoneId":"Asia/Karachi","isActive":true,"googleMapsUrl":"https://maps.app.goo.gl/AbC123","taxEnabled":true,"taxRateBasisPoints":1800,"taxMode":0}` | Existing StoreView |
| PUT `/organizations/{org}/stores/{store}` | Complete existing LocationRequest, with optional Maps/tax fields | StoreView |
| PUT `/organizations/{org}/stores/{store}/google-maps` | `{"googleMapsUrl":"https://www.google.com/maps?q=Karachi"}`; null clears | StoreView |
| POST `/organizations/{org}/stores/{store}/location-images` | Multipart repeated `files` parts, no manually constructed boundary | StoreImageView[] of newly added images |
| DELETE `/organizations/{org}/stores/{store}/location-images/{image}` | None | null |
| POST `/stores/{store}/registers` | `{"name":"Till 1","isActive":true}` | `{id,storeId,name,isActive}` |
| PUT `/stores/{store}/registers/{register}` | `{"name":"Till 2","isActive":true}` | RegisterView |
| PUT `/stores/{store}/registers/{register}/cashiers` | `{"cashierIds":["<cashier UUID>"]}` | `{registerId,cashierIds}` |
| POST `/organizations/{org}/accounts` | `{"name":"Alex","userName":"alex.cashier","password":"<secure 9–128 chars>","role":3,"storeIds":["<store UUID>"],"registerIds":["<register UUID>"]}` | `{id,name,userName,role,isActive,storeIds,registerIds}` |
| PUT `/accounts/{account}/assignments` | `{"storeIds":["<store UUID>"],"registerIds":["<register UUID>"]}` | AccountView |
| DELETE `/records/{kind}/{id}` | None; kind=organization/store/register/user | null; dependencies may return 409 |
| POST `/products` | `{"storeId":"<store UUID>","name":"Cocoa","sku":"COCOA-100","barcode":"1234567890123","category":"Pantry","description":"100 g","confirmedSimilarIds":[]}` | `{id,organizationId,storeId,name,sku,barcode,category,description,syncStatus,createdAt}` |
| DELETE `/products/{product}` | None | null; Pending only and no blocking dependencies |
| GET `/api/v1/catalog/review-queue?organizationId={org}` | None; existing pagination | Directory of `{id,name,sku,barcode,price,categoryId,submittedAtLocationId,createdOn}` |
| POST `/api/v1/catalog/products/{product}/review` | `{"approved":true,"reason":"Verified catalog metadata"}`; false rejects; reason required max 300 | `{id,categoryId,parentProductId,name,sku,barcode,price,minimumAge,isTaxable,isActive,mergedIntoId}` |

The sole added parameter is `organizationId` on the existing review-queue GET:
required for PlatformAdmin; tenant reviewers retain their previous default and
cannot use it to inspect another organization. Other endpoint bodies are
unchanged. No account-update/product-edit endpoint was added. Tenant APIs cannot
create/promote/manage PlatformAdmin accounts. Platform can create roles 0/1 with
empty assignment arrays, role 2 with target-organization storeIds and empty
registerIds, or role 3 with exactly one target-organization store and registers
belonging to it. Assignment replacement revokes target sessions.

Frontend implementation requirements:

1. Keep the platform session unchanged. Use the organization selected in platform
   navigation in explicit org routes; use authoritative record IDs for routes
   that derive target scope. Do not overwrite session claims, impersonate a
   tenant user, or call selected-store on behalf of PlatformAdmin.
2. Extend platform organization/store detail navigation with creation/edit,
   account, register, image and tax controls. Use scoped directory endpoints to
   load options; never mix stores/accounts/registers from different tenants.
   Register creation followed by cashier assignment uses separate keys and
   handles assignment failure independently.
3. Add platform account creation role choices 0–3 and existing assignment/deletion
   controls. No role-4 option, role promotion, self-deletion, password inspection,
   credential reset or invented name/status-edit API. Preserve 409 safeguards
   for historical dependencies and session revocation behavior.
4. Add target-store product creation with existing similar-name confirmation.
   Omit registerId for platform creation; if supplied, it must belong to storeId.
   Confirmation IDs must come from that target organization's conflict response.
   Preserve SKU/name uniqueness failures. New products always remain Pending.
5. Add review navigation scoped by organizationId, with approve/reject and a
   reason input. Review queue uses createdOn; alpha products use createdAt.
   Successful review does **not** mean Synced. Refresh the queue and alpha
   catalog; show no Mark Synced control. Eligible Pending deletion is allowed
   across target stores but remains blocked for Synced/dependent products.
6. Preserve existing image flow: create store first, then multipart batch with
   another key; authenticated image GET is
   `/api/v1/alpha/stores/{store}/location-images/{image}`. Keep eight-image,
   5 MiB/file JPEG/PNG limits, private proxy/no-store and object-URL cleanup.
   Mismatched existing image/store on deletion now returns 404; genuinely absent
   image deletion remains successful. Tax quote-review safeguards remain intact.
7. Preserve idempotency keys across ambiguous retries. Changed target scope or
   payload with the same operation/key is 409, including platform requests.
   Display ProblemDetails and validation errors without discarding form input.
   A replay is a historical snapshot; refresh current records after success.
8. Keep cashier checkout, quote/save/complete, cashier register lookup/selection,
   financial-record writes/deletion, payments/replay, stock adjustments, merges,
   unsupported product editing and synchronization controls unavailable to
   PlatformAdmin. Financial/history inspection stays read-only. Extend the
   server proxy allowlist only for the exact authorized routes/methods above.

No new database migration/configuration is needed for this permission extension.
The earlier alpha/tax/media migrations and ImageSharp Release license remain
prerequisites. No production migrations, resets or deployments were performed by
this extension. The existing locally running backend needs a normal restart to
load the newly built assembly before frontend verification.


## Owner/Admin hierarchy and persistent review state (2026-12-03)

Enable own-organization controls for organization name editing; store
creation/editing/deletion and tax/Maps/images; register creation/editing/deletion;
Manager/Cashier creation, assignment replacement and eligible account deletion;
register cashier memberships; catalog creation, review and eligible Pending
product deletion. Use the [complete role/action matrix and exact route/body/result
examples](ALPHA_API.md#organization-administration-hierarchy-and-review-status-2026-12-03).
No frontend code was modified.

Creation/editing pages can target either of an organization's stores without
calling selected-store or assigning the organization admin to those stores.
Load scoped store/register/account directories for assignment selectors. For a
cashier require exactly one store; restrict register choices to that store.
Moving stores replaces the whole store/register set atomically. Manager forms
permit multiple stores and no registers. Role pickers for Owner/Admin show only
Manager (2) and Cashier (3); never expose promotion or management of roles 0/1/4.
Retain dependency confirmation/errors, session-revocation notices, and self
account protection. Organization deletion/creation stays platform-only.

Display separate review and synchronization badges from ProductView.reviewStatus
and ProductView.syncStatus. reviewStatus is exactly pending/approved/rejected/
not-required; not-required includes never-reviewed historical records and admin
creations and must not be displayed as approved. Lists, detail and assigned
cashier lookup all return it. On review success refetch alpha detail/list: the
existing review response remains legacy ProductResponse. Queue absence must
never imply approval. Rejection hides the product from available cashier lookup,
while administrative list/detail retain its rejected status. Synced protection
and the ban on manual synchronization remain unchanged.

Keep cashier quote, save, and explicit completion controls restricted to the
owning authorized cashier. Administrative hierarchy grants no financial or
inventory mutation rights, completed-sale editing/deletion, unsupported product
editing/merge, offline replay, payment processing or cashier impersonation.
Do not derive permissions by changing bearer claims. Keep no-store media access,
multipart limits, complete store PUT semantics, tax revision and cashier review
safeguards. A reused key with changed scope/payload returns 409; revoked sessions
cannot replay writes. See ALPHA_VALIDATION.md for actual tests/builds and pending
SQL Server/Release-license/deployment prerequisites.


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

## Persisted discount configuration backend (2026-12-04)

The frontend preview remains unsaved until separately integrated. Its exported
JSON is not accepted directly. Use the complete [discount DTO/API mapping and
examples](ALPHA_DISCOUNTS.md), plus generated OpenAPI: twenty explicit
`benefit.type` variants replace the preview's values dictionary. The new API is
PlatformAdmin-only for every read/write; never expose it to other personas or
infer target scope from the platform account's home organization.

Add only the nine exact organization-scoped methods listed in the contract to
the server proxy allowlist. Use the existing alpha client, server-held session,
no-store/origin protections and UUID idempotency. Load directory/detail and the
independent exclusion policy; show persisted revisions rather than preview
flags. Create starts Draft revision 1. Edit sends
`{expectedRevision,configuration}` as full replacement; disabled optional rules
must be omitted/reset to defaults so old restrictions clear. Global exclusions
use a separate PUT with their own revision (0 before first save), payload/key
and independent success/failure handling. Saving a discount never saves them.

Map money/percent decimal strings exactly to integer minor units/basis points,
reject excess precision and use the actual organization currency. Keep selected
category/product/store IDs, discard RecordChoice names. `target` maps qualifying;
reward stays separate for reward-bearing structures. Group audience needs a
structured provider/subjectType/externalId selection; notes alone are not proof.
Map weekdays Mon–Sun to 1–6,0; convert datetime-local with the chosen IANA zone
to an explicit offset instant, rejecting ambiguous/nonexistent choices until
resolved. Server rejects offset-free instants and overnight windows.

Render lifecycle draft/configured/paused/archived independently from readiness.
Configured means marked complete for administrative review, never enabled/live.
Always show that execution is unavailable; surface stable integration blocker
codes. There is no redemption counter, discount evaluation, issuance, payout,
shipping, loyalty or subscription capability. Archive preserves history and is
terminal; no DELETE action exists. Handle field-specific 400 errors and 409 by
keeping form values, fetching current state and explicit reconciliation; do not
blindly retry under a new revision. Same-key success is a historical snapshot;
refetch detail after changes, including global exclusions that can change
readiness without changing the offer revision.

Deploy `20261203220348_AlphaDiscountConfiguration` before enabling management.
No frontend source was modified and no operational migration/data mutation was
run. Preserve all existing cashier quote/review/save/complete flows unchanged;
never call discount configuration endpoints as part of operational checkout.
