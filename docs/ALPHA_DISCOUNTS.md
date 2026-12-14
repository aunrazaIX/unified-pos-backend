# Organization discount configuration — configuration only

> **Superseded in part (2026-12-15).** There is now an `active` lifecycle state, and active discounts in the executable subset are applied at quote/save/complete. See "Discounts at checkout" in ALPHA_API.md. `configured` still never executes. The rest of this document still applies to configuration shape and validation.

Contract date: 2026-12-04 (Asia/Karachi). This is the backend contract for the
frontend's unsaved preview, not acceptance of its exported JSON as a request.
No configuration, lifecycle state or policy in this phase applies a discount.
Quote/save/complete calculations, existing drafts, completed sales, payments,
stock and catalog creation/review behavior are unchanged. No frontend was edited.

## Authorization and transport

Only PlatformAdmin (numeric role 4) can call **any** endpoint below. Owner,
Admin, Manager and Cashier receive 403, including reads. Require the existing
JWT and active, unexpired, non-revoked session and persisted role. Platform uses
the explicit organization UUID in the route; no home-organization default,
store assignment, selected store or impersonation. Wrong organization/discount
pair returns 404. Every reference must belong to the explicit organization.

Every response uses the normal HTTP 200 `{success:true,data:...,message:""}`
envelope and `Cache-Control: no-store, private`. Every POST/PUT requires a
non-empty UUID `Idempotency-Key`. Same key/payload/scope replays the successful
response snapshot; altered organization, ID, revision or payload is 409. Cached
readiness is historical: GET detail after writes/replays or global-policy changes.
Normal session, rate limiting and ProblemDetails behavior applies. JSON request
bodies for configuration create/update and policy update are capped at 256 KiB;
configuration snapshots additionally have a 65,536-character bound. No DELETE
route is provided; use terminal archival.

All paths start `/api/v1/alpha/organizations/{organizationId}`:

| Method/path | Request | Envelope data |
|---|---|---|
| GET `/discounts` | standard `currentPage`, `pageSize`, `searchString` | `DataListResponse<DiscountSummary>` |
| GET `/discounts/{id}` | none | `DiscountView` |
| POST `/discounts` | `ConfigurationInput` | `DiscountView`, state draft, revision 1 |
| PUT `/discounts/{id}` | `{expectedRevision,configuration: ConfigurationInput}` | replaced `DiscountView`, next revision, state draft |
| POST `/discounts/{id}/lifecycle` | `{expectedRevision,state}` | `DiscountView`, next revision |
| GET `/discounts/{id}/versions` | standard page parameters; no nonempty searchString | `DataListResponse<VersionView>` |
| GET `/discount-product-exclusions` | none | `{organizationId,revision,productIds}` |
| PUT `/discount-product-exclusions` | `{expectedRevision,productIds:UUID[]}` | `{organizationId,revision,productIds}` |
| GET `/discount-product-exclusions/versions` | standard page parameters; no nonempty searchString | `DataListResponse<PolicyVersionView>` |

Directory page defaults/bounds: currentPage=1 (1–1,000,000), pageSize=25 (1–100),
searchString at most 100 chars, case-insensitive **name substring**, not trimmed
by the server. Order: uppercase name, name, ID ascending under database
collation. Includes all states, including archived. `totalCount` is before
pagination. Empty/out-of-range pages return empty items. Histories sort by
revision descending; each version is a snapshot, not a statement of current
readiness or current global exclusions.

`DiscountSummary` is `{id,organizationId,name,type,currency,state,revision,
executable:false}`. Detail:

```json
{
  "success": true,
  "data": {
    "id": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
    "organizationId": "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
    "state": "draft",
    "revision": 1,
    "configuration": {
      "name": "Summer",
      "description": "",
      "currency": "PKR",
      "benefit": {"type":"percentage","basisPoints":1250,"level":"item"},
      "qualifying": {"mode":"all","categoryIds":[],"productIds":[],"excludedCategoryIds":[],"excludedProductIds":[]},
      "reward": null,
      "application": {"method":"manual","coupon":null},
      "availability": {"storeIds":[],"channel":"both","startsAt":null,"endsAt":null,"timeZone":"UTC","weekdays":[],"dailyStart":null,"dailyEnd":null},
      "conditions": {"minimumSpendMinor":null,"minimumQuantity":null,"maximumSavingMinor":null,"excludedItemsCountForMinimum":false},
      "usage": {"totalUses":null,"usesPerCustomer":null,"applicationsPerSale":null},
      "audience": {"kind":"everyone","reference":null,"notes":null},
      "combination": {"mode":"exclusive","groups":[],"calculationOrder":"product-first","priority":0}
    },
    "readiness": {"configurationReady":true,"executable":false,"blockers":["discount-application-not-implemented"]},
    "globalExclusionRevision": 0,
    "createdAt": "2026-12-04T00:00:00Z",
    "updatedAt": "2026-12-04T00:00:00Z"
  },
  "message": ""
}
```

`VersionView` is `{revision,state,configuration,actorId,createdAt}`.
`PolicyVersionView` is `{revision,productIds,actorId,createdAt}`. Versioned actor
IDs identify the acting platform account, which can belong to another org; no
credential or customer information is included. No usage/redemption counters
are created or returned.

## Minimal requests, defaults and replacement

A minimal valid request is:

```json
{"name":"Summer","benefit":{"type":"percentage","basisPoints":1250}}
```

Name is trimmed, required, max 100; optional description defaults empty, trimmed,
max 1000. Type lives **inside benefit**, not a separate free-form dictionary.
Currency can be omitted; the server snapshots the organization's currency. If
supplied, it must exactly equal that currency. No conversion is performed.

Omitted optional sections use the full defaults in the detail example. A
reward-capable benefit defaults its separate reward target to `mode:all` with
empty inclusion/exclusion arrays. Other types must omit `reward`; providing a
separate reward selection for them is invalid. Explicit null is not a substitute
for required benefit fields. Use omitted sections for defaults and empty arrays
or omitted sections to remove restrictions on replacement.

PUT replaces the **complete** configuration; it is not a patch. For example:

```json
{"expectedRevision":1,"configuration":{"name":"Summer revised","benefit":{"type":"fixed-cart","amountMinor":500}}}
```

This clears the prior coupon, store/schedule restrictions, conditions, usage,
audience/group reference, combinations, reward target and other old settings.
It does not modify the global exclusion policy. Coupons supplied with a method
other than coupon are normalized to null. Combination groups supplied with a
mode other than combinable are cleared. Everyone clears the eligibility
reference. Inactive target inclusion arrays are rejected rather than treated as
hidden restrictions. Unknown properties anywhere in input/benefit/value/targets
are rejected; do not send the preview's entire object.

## Benefit types and exact payload fields

Every row below describes the object at `configuration.benefit`. Required
numeric benefit values are positive unless explicitly described otherwise.
Optional choice fields have the defaults shown. Do not send fields belonging
to another type. All quantities/points are whole integers 1–1,000,000, monetary
benefits/prices are integer minor units 1–10,000,000,000, and non-free percentages
are 1–10000 integer basis points. A zero promotional/bundle/unit price is not a
free gift; use the explicit free reward structure.

`Value` is one of these explicitly validated shapes:

- `{method:"free"}`: persisted/returned as `{method:"free",basisPoints:0,amountMinor:0}`.
  Supplied numeric free values are normalized to zero, not retained.
- `{method:"percentage",basisPoints:1250}`: amountMinor must be omitted/null.
- `{method:"amount",amountMinor:500}`: basisPoints must be omitted/null.
- `{method:"price",amountMinor:500}`: set unit/reward price; basisPoints omitted/null.

Only the methods listed per row are allowed; a method default of free does not
make free legal for a voucher, cashback or tier.

| type (same preview ID) | Other fields in benefit |
|---|---|
| percentage | `basisPoints`; `level:"item"` (default) or `"cart"` |
| fixed-item | `amountMinor` |
| fixed-cart | `amountMinor` |
| special-price | `priceMinor` |
| quantity-tier | `tiers:[{minimumQuantity,value:Value}]`; methods percentage/amount/price |
| spend-tier | `tiers:[{minimumSpendMinor,value:Value}]`; methods percentage/amount |
| graduated | `tiers:[{minimumQuantity,value:Value}]`; methods percentage/price |
| threshold | `thresholdMinor`, `basisPoints` |
| bundle | `quantity`, `priceMinor`, `composition:"any"` (default) or `"one-each"` |
| mix-match | `quantity`, `priceMinor` |
| buy-get | `buyQuantity`, `rewardQuantity`, `reward:Value` (default free), `selection:"cheapest"` (default), `"most-expensive"` or `"customer"` |
| second-item | `basisPoints`, `selection:"cheaper"` (default) or `"second-scanned"` |
| cheapest | `buyQuantity`, `rewardQuantity` (no greater than buyQuantity), `basisPoints` |
| free-gift | `rewardQuantity`, `selection:"customer"` (default) or `"cheapest"`; implicit free value |
| cross-category | Same fields as buy-get, with separate qualifying/reward scopes |
| next-voucher | `value:Value` using percentage/amount; `validDays` 1–3650 |
| shipping | `value:Value` using free/percentage/amount; omitted value defaults free |
| cashback | `value:Value` using percentage/amount; `destination:"store-credit"` (default) or `"external"`; `delayDays` 0–3650 (default 0, no configured delay) |
| loyalty | `points`, `amountMinor` |
| subscription | `basisPoints`, `cycles` 1–1200 |

Tiers require 1–10 rows with strictly increasing, distinct positive thresholds;
quantity thresholds are integers, spend thresholds are minor units. Every tier
uses the same benefit method. Graduated thresholds describe inclusive band
starts, with the next threshold as the exclusive end and the last open-ended;
units below the first threshold have no configured band. This is stored metadata,
not a pricing algorithm. `one-each` bundles require an explicit qualifying
product selection and quantity equal to the number of distinct selected product
IDs. Buy/get qualifying and reward selections remain independent; no unit reuse,
allocation, tax treatment or cart execution is inferred by saving them.

## Targets, exclusions and references

`qualifying` and (buy-get/cross-category/free-gift/next-voucher only) `reward`
each use:

```json
{"mode":"categories","categoryIds":["<category UUID>"],"productIds":[],"excludedCategoryIds":[],"excludedProductIds":["<product UUID>"]}
```

Modes are `all` (default), `categories` or `products`. Category/product mode
requires at least one corresponding inclusion; arrays for the other modes must
be empty/omitted. Each of the four arrays is bounded to 100 UUIDs before
deduplication. Empty UUIDs are invalid. IDs are deduplicated and sorted; names
from the preview's RecordChoice are display-only and not accepted as references.

Exclusion precedence is mandatory: organization-wide product policy, then
per-target excluded product/category, then inclusions. Selecting a product does
not override its excluded category. Every selected category being explicitly
excluded, or every explicit product being excluded/unavailable, is invalid.
The configuration membership helper only checks metadata; it is not a checkout
evaluator. Empty eligibility today never means fall back to all products.

All referenced products/categories/stores must exist in the target organization,
including exclusions. Included products must be active, unmerged and have
minimumAge=0; included stores must be active. Excluded products may be inactive,
merged or restricted: exclusion must remain effective. Qualifying and reward
membership are stored separately and are not substituted for each other.

Current references have tenant-composite restrictive FKs to existing Category,
Product and Location records. Normal product/store deletion returns 409 when
referenced, including archived offers/global policy. Editing away a restriction
removes its current FK reference but retains its historical JSON snapshot.
Category tables are reused; none is duplicated. If a referenced record becomes
inactive/merged or is otherwise unavailable, detail marks configurationReady=false
with `unavailable-or-excluded-references` and retains the original IDs/mode.
It never removes an ID or broadens a selection on read.

Global policy GET before first save is `{organizationId,revision:0,productIds:[]}`
and does not write. PUT is independent and revision-controlled:

```json
{"expectedRevision":0,"productIds":["<product UUID>"]}
```

Up to 500 product IDs before deduplication, including inactive own-organization
products. Empty `productIds:[]` explicitly clears on PUT using the latest
revision; omission is invalid. First save returns revision 1. Saving any
individual discount cannot overwrite this policy. Policy changes can block
existing explicit product targets without modifying their revisions or snapshots;
GET detail reports the current `globalExclusionRevision` and readiness.
Future cart-level allocation must exclude these products from every saving as
well as from item/reward selection. Policy configuration does not implement
that future allocation.

## Optional rules

- `application`: method manual (default), automatic, coupon or approval. Coupon
  mode requires coupon; trim and uppercase invariantly; 1–64 ASCII chars matching
  `[A-Z0-9][A-Z0-9_-]{0,63}`. Current coupons are unique within organization,
  including archived records. Same code in another organization is allowed.
  Replacing/removing a coupon releases its current reservation; history remains.
  There is no redemption/issuance API or counter.
- `availability`: storeIds empty means all organization stores; otherwise max
  100 UUIDs. channel both (default), pos or ecommerce, stored metadata only.
  Optional startsAt/endsAt are offset-bearing RFC3339 instants; end must be after
  start. timeZone is an IANA ID or UTC, default UTC (blank normalizes UTC).
  weekdays is 0 Sunday–6 Saturday, deduplicated/sorted; empty means every day.
  Daily times are TimeOnly JSON `HH:mm:ss`, with minute precision, supplied
  together and end strictly greater than start. No equal/full-day or overnight
  windows; omit both for all day or split an overnight offer.
- Schedule semantics for future execution: absolute interval [startsAt,endsAt),
  recurring weekday/daily [dailyStart,dailyEnd) interpreted in the explicit zone
  and intersected with absolute restrictions. Compare local wall times for each
  instant: a spring-forward missing time has no instant; both fall-back repeated
  instants belong when their wall times belong. Inputs for absolute dates must
  already have an offset; the frontend must resolve/reject ambiguous/nonexistent
  datetime-local choices before conversion. No schedule worker is implemented.
- `conditions`: minimumSpendMinor, minimumQuantity, maximumSavingMinor optional
  positive values under the bounds above. ExcludedItemsCountForMinimum defaults
  false; it affects future qualification only, never exclusion of reward/allocation.
- `usage`: totalUses, usesPerCustomer, applicationsPerSale optional positive
  integers up to 1,000,000. Per-customer cannot exceed configured total. Omitted
  means unrestricted. Explicit zero is rejected (not unlimited or disabled).
- `audience`: kind everyone (default), first-purchase, group, birthday, employee,
  student, subscriber or reengagement. Optional notes max 1000 are descriptive
  only and never evidence. Group requires structured
  `reference:{provider,subjectType,externalId}` (required nonblank fields, max
  64/100/100); other restricted audiences may supply one. They are opaque external
  integration references scoped by this organization's configuration, not a
  verified membership/customer assertion. Everyone clears reference. Every
  restricted audience remains non-executable pending authoritative integration.
- `combination`: mode exclusive (default), best or combinable. Combinable requires
  1–5 groups from product/cart/shipping/loyalty/voucher; duplicates removed. Other
  modes clear groups. calculationOrder product-first (default) or cart-first;
  priority integer 0–1,000,000, lower first. No stacking/evaluation is implemented.

## Lifecycle, concurrency, history and readiness

States are `draft`, `configured`, `paused`, `archived`. There is deliberately no
`active`, `live` or `enabled` state. Creation is always draft revision 1. Any
configuration replacement increments revision and resets draft. Lifecycle rules:

- draft → configured or archived;
- configured → draft, paused or archived;
- paused → draft, configured or archived;
- archived is terminal; no further edits/transitions.

Same-state transitions and stale revisions are 409. Configured requires current
references to be available/nonempty after exclusions. This marks administrative
configuration completeness only, **never execution**. Revision increments are
protected by expectedRevision, EF concurrency tokens/rowversion, unique version
indexes and the existing serializable unit of work. Two writers cannot silently
replace each other's values. Lifecycle/update/policy changes create immutable
snapshots and AuditEvents in the target organization. Policies start at revision
0 when absent; all subsequent writes require their returned revision.

`readiness.configurationReady` describes current reference validity independently
of lifecycle. A syntactically valid dependent configuration can be ready for
configuration review while its execution integrations remain blocked.
`readiness.executable` is **always false**. Blocker codes:

| code | Meaning |
|---|---|
| discount-application-not-implemented | Always present for every offer |
| unavailable-or-excluded-references | Current reference/explicit target is unavailable or globally excluded |
| voucher-integration-required | Next-purchase issuance, redemption and reversal missing |
| shipping-integration-required | Shipping charges/eligibility missing |
| award-ledger-and-settlement-required | Cashback/store-credit/external rebate ledger, settlement, reversal missing |
| loyalty-ledger-required | Authoritative balance/redemption ledger missing |
| subscription-billing-required | Subscription identity/cycle/billing missing |
| customer-eligibility-integration-required | Audience identity/eligibility missing |
| redemption-ledger-required | Total/per-customer usage enforcement missing |
| coupon-redemption-not-implemented | Coupon validation/redemption missing |
| discount-approval-not-implemented | Application-time manager approval missing |
| combination-evaluation-not-implemented | Best-offer/combination evaluation missing |

History retains old configuration/lifecycle independent of future policy edits.
Archive retains rows, coupon reservation and current FK references. No ordinary
hard delete is allowed for discounts/policies/version records. The pre-existing,
explicitly documented Platform organization DELETE remains a full tenant purge;
its transaction includes these new dependent tables so existing organization
cleanup stays atomic. No organization deletion or historical purge was executed
by this implementation.

## Monetary conversion and errors

Requests contain strict JSON integer numeric values, not frontend decimal strings.
No float or rounding conversion occurs in the backend. For the seven existing
alpha checkout currencies (PKR/USD/EUR/GBP/AED/CAD/AUD), convert a decimal money
string with at most two fractional digits to integer minor units by decimal
string arithmetic (`"12.34"` → 1234; `"12"` → 1200; `"0.01"` → 1). Convert a
percentage with at most two fractional digits the same way (`"12.34"%` → 1234
bps). Reject excess precision, exponent notation, negative values and out-of-range
results. Do not use parseFloat × 100 or silently round. Zero is reserved for
normalized free values, no-delay days, revision 0 before a policy exists and
priority 0; it is not a valid non-free benefit/limit. If an organization uses a
currency outside existing alpha checkout currencies, obtain its authoritative
minor-unit definition before mapping decimal prices; never assume a conversion
factor or convert it to another currency. The backend stores the supplied
integer minor units in that organization's unchanged currency.

400 errors include field keys, using standard ProblemDetails `errors`, e.g.:

```json
{"status":400,"title":"Request failed","detail":"Request validation failed.","errors":{"benefit.basisPoints":["Use 1–10000 basis points (0.01–100%)."]},"traceId":"..."}
```

Other keys include `application.coupon`, `qualifying.categoryIds`,
`qualifying.excludedCategoryIds`, `qualifying.productIds`,
`qualifying.excludedProductIds`, corresponding `reward.*`, `qualifying`/`reward`
(all selected products unavailable), `availability.storeIds`,
`availability.timeZone`, `availability.endsAt`, `availability.dailyEnd`,
`benefit.tiers[1].minimumQuantity`, `usage.usesPerCustomer`, `audience.reference`
and `combination.groups`. JSON/model-binding errors can use framework JSON paths
such as `$.benefit` and the existing validation title. Unauthorized 401, denied
403, missing 404, stale revision/lifecycle/idempotency/FK/constraint conflict 409,
rate limit 429 and host size 413 retain existing behavior. Coupon preflight is
field-specific 400; a concurrent unique-index conflict can be generic 409.
Never discard form input on failure or blindly resubmit a stale revision.

## Exact mapping from the current frontend preview

Do not POST its export wrapper or full DiscountConfiguration. Map:

| Preview | Production |
|---|---|
| organizationId | Explicit route only; never home-org fallback |
| schemaVersion, persisted, enabled, respectProductExclusions | Omit; server contract/state/exclusion precedence are authoritative |
| name/description/currency | Same fields; currency optional assertion against organization |
| type | benefit.type (same 20 IDs) |
| values.percentage | benefit.basisPoints after percent string conversion |
| values.level Item level/Cart level | benefit.level item/cart |
| values.amount/price/threshold | amountMinor/priceMinor/thresholdMinor after money conversion |
| values.bundleQuantity | benefit.quantity |
| values.composition One of each selected product/Any eligible units | composition one-each/any |
| values.buyQuantity/rewardQuantity/validDays/points/cycles/delayDays | Corresponding integer benefit fields |
| rewardMethod Free/Percentage off/Amount off/Set price | Value.method free/percentage/amount/price, with rewardValue mapped to appropriate basisPoints or amountMinor |
| cashback Percentage of eligible spend/Fixed amount | Value.method percentage/amount |
| cashback Store credit/External rebate | destination store-credit/external |
| buy-get/cross-category reward values | benefit.reward; target selection remains configuration.reward |
| next-voucher/shipping/cashback reward values | benefit.value |
| second-item Cheaper item in pair/Second scanned item | selection cheaper/second-scanned |
| reward Cheapest eligible/Most expensive eligible/Customer chooses | selection cheapest/most-expensive/customer |
| tiers[].threshold | minimumQuantity (quantity/graduated) or minimumSpendMinor (spend tiers) |
| tiers[].value + values.tierMethod | each tier's typed Value with one consistent method; Set unit price maps price, Amount off each item/cart maps amount |
| target | qualifying: mode plus RecordChoice IDs only, not names |
| reward | reward target only for buy-get/cross-category/free-gift/next-voucher; otherwise omit |
| organizationExcludedProducts | Separate policy GET/PUT; never part of configuration create/update |
| activation/coupon | application.method/coupon; approval is application-time metadata only |
| storeIds/channel | availability.storeIds/channel |
| startsAt/endsAt/timeZone/days/dailyStart/dailyEnd | availability; convert datetime-local to explicit offset instants; days Mon/Tue/Wed/Thu/Fri/Sat/Sun to integers 1/2/3/4/5/6/0; HH:mm to HH:mm:00 |
| minimumSpend/minimumQuantity/maximumSaving/excludedItemsCountForMinimum | conditions; money strings → minor integers; blank optional values → omit/null |
| totalUses/customerUses/saleUses | usage.totalUses/usesPerCustomer/applicationsPerSale; blank → omit/null |
| audience | audience.kind (preview first-purchase/group/etc retained) |
| audienceReference | Optional descriptive audience.notes; do not invent provider/identity from notes; group needs separately selected structured reference |
| stacking/combineWith/order/priority | combination.mode/groups/calculationOrder/priority; Product offers/Cart offers/Shipping offers → product/cart/shipping |

Frontend follow-up: allowlist only these exact platform-management methods,
retain server-held session/no-store/origin checks and UUID keys, load authoritative
directory/detail/policy state, retain both revisions independently, and handle
409 by fetching latest state for explicit reconciliation. Do not call these APIs
from cashier checkout or label configured as active/live. Preserve all existing
cashier quote/review/save/explicit-completion sequencing.

## Migration and rollout

Apply additive migration `20261203220348_AlphaDiscountConfiguration` after the
existing store media schema. It adds five tables (DiscountConfiguration,
DiscountConfigurationVersion, DiscountExclusionPolicy,
DiscountExclusionPolicyVersion, DiscountReference), Product/Category tenant
alternate keys, restrictive composite FKs, coupon/policy/version uniqueness,
revision tokens and shape/JSON checks. Existing tables, migrations and business
records are retained. Down refuses to drop populated discount tables. Prefer a
forward repair after use. `AlphaDiscountConfiguration.sql` is the idempotent
migration script; review/apply with the deployment identity before enabling the
frontend management UI. The implementation initially generated the migration only. On subsequent explicit authorization (2026-12-04), it was applied to local and remote UnifiedPOS databases; both report no pending migrations. See ALPHA_VALIDATION.md for targets and verification.

No new package, worker, secrets or checkout configuration is required. The SQL
Server integration test uses only a generated disposable database selected by
POS_TEST_SQLSERVER; it tests migration, concurrent revisions, FK guards,
immutability and tenant cleanup, never the operational database. See
ALPHA_VALIDATION.md for executed results and remaining integration limits.
