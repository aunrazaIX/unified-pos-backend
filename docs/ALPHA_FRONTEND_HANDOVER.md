# Frontend alpha integration handover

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
| Org/platform organization stores and `/stores`, `create-store` | GET `/organizations/{org}/stores`; GET `/records/store/{id}`; POST/PUT `/organizations/{org}/stores[/{id}]`; LocationRequest/StoreView | Org admin writes own stores; Platform reads. Map timeZone -> timeZoneId. Preserve structured address fields. Map taxSettings/receiptSettings to inert taxSettingsNotes/receiptSettingsNotes, not live tax/receipt settings. Set isActive explicitly. |
| `/administrators`, org store administrators, `create-store-admin` | GET `/organizations/{org}/accounts`; POST same path with AccountInput role=2 | Organization admin creates own store admins; storeIds supports many assigned stores. Username/password/name validation is server-enforced; production creation requires 9–128 character passwords (local frontend previously accepted 8). |
| `update-store-access` | PUT `/accounts/{user}/assignments`; `{storeIds,registerIds:[]}` -> AccountView | Organization admin only for own Manager. Existing assignments come back in AccountView. Assignment replacement revokes target sessions; removed store access takes effect immediately. |
| `/my-stores`, `/select-store`, header Switch store | GET `/context`, GET `/organizations/{org}/stores`; POST `/selected-store` with `{storeId}` | Manager must explicitly select an active assigned store. Selection belongs to server session. 403 select/assignment mismatch; 401 after session revocation. Do not reuse a previously saved local selectedStoreId as authority. |
| Store overview `/workspace/{store}` and organization store detail | GET `/records/store/{id}`, directory totalCount values and `/organizations/{org}/activity?storeId=...` | Platform/org admins inspect; Manager selected store; cashier own store. Activity separates draft/completed and currencies. No pricing/stock readiness is inferred. |
| Register directory/detail and `create-register` | GET `/organizations/{org}/stores/{store}/registers`, GET `/records/register/{id}`; POST `/stores/{store}/registers`; RegisterView | Selected-store Manager writes, Platform/org admins inspect, cashier sees only own assigned registers. If create form includes cashierIds, create register first, then PUT register cashiers with a distinct idempotency key. A failed assignment does not undo register creation; show that state and allow retry. |
| `assign-register-cashiers` | PUT `/stores/{store}/registers/{register}/cashiers`; RegisterCashiersInput | Atomic replacement, multiple cashiers supported. Infer current membership from scoped AccountView.registerIds, never from a single cashier field on RegisterView. Other register memberships remain intact. 400 foreign-store cashier; 403 selection; 409 bounded batch/dependency conflict. |
| Cashier directory, `create-cashier` | GET `/organizations/{org}/accounts?storeId=...`; POST same path with AccountInput role=3, one storeId and registerIds | Selected-store Manager only for writes. Preserve name separately from username. Cashiers can have many registers in this store. Platform/org admin inspection is read-only. |
| `assign-cashier-registers` | PUT `/accounts/{cashier}/assignments`; `{storeIds:[store],registerIds:[...]}` | Selected-store Manager. Atomic assignment replacement, revokes sessions. No need to select an exclusive legacy shift/register session for alpha checkout. |
| `delete`, `delete-register`, `delete-cashier` | DELETE `/records/{organization|store|register|user}/{id}` | Same persona ownership as creation. Keep existing frontend confirmation. Dependency conflict is 409; never hide it as successful deletion. Unused account deletion removes auth sessions/assignments explicitly; historical sales/drafts/shifts block it. |
| Pending/Synced store routes and shared cashier catalog | GET `/organizations/{org}/products?status=pending|synced[&storeId=origin]`; ProductView | Store route supplies storeId to filter origin; cashier shared catalog omits it and fetches both statuses if needed. Product origin does not limit shared organization visibility. Store manager still needs selected-store context. No manual Mark synced action. |
| Product details `/workspace/{store}/products/{product}` | GET `/products/{id}` | Same shared organization visibility, origin determines deletion rights. Legacy products can have null storeId; show unresolved provenance rather than inventing a store. |
| `create-product` | POST `/products`; ProductInput without registerId | Selected originating-store Manager. Response always Pending. Category is required backend metadata; map text directly. No price or stock is accepted by this metadata contract. |
| `create-cashier-product` | POST `/products`; ProductInput with assigned registerId/storeId and barcode | Cashier quick-add is also Pending. Preserve current cart while this independent request runs. 409 similarProducts must be shown and explicitly confirmed by IDs; exact duplicate names/codes cannot be confirmed away. |
| `delete-product` | DELETE `/products/{id}` | Selected originating-store Manager, Pending only. References from drafts/completed sales/legacy inventory block with 409; no historical lines are cascaded. |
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
5. Preserve the existing persona landing routes and linked inspection pages. Server 403/401 responses are authoritative even if local UI permissions or stale assignments appear to allow an action. Keep organization/store/register inspection read-only for the personas described above.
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
  Platform settings are read-only; store-admin/cashier cannot edit them.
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
