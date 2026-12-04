# Alpha validation and change inventory

Initial validation: 2026-11-30. The frontend was inspected read-only and was not changed. Subsequent user-authorized database migration application is recorded below.

## Results

- Full solution builds successfully with .NET SDK 10.0.401.
- Regression suite: **55 passed, 0 failed, 1 skipped (56 total)**.
- SQL Server test is explicitly skipped because `POS_TEST_SQLSERVER` is not configured. It exercises fresh migration application, real concurrent idempotent completion, stale-save rowversion rejection, name uniqueness and transactional rollback on an isolated generated test database. InMemory tests are not evidence that SQL Server locking/constraints or production migration rollout have been executed.
- Live temporary localhost API smoke check passed: health, generated OpenAPI (80 paths, including 23 alpha paths), bearer security and anonymous auth descriptions, unauthenticated alpha 401 ProblemDetails and no-store headers. Bootstrap was disabled and database connectivity was not used. The process was stopped after validation. `docs/openapi.json` is the exported snapshot with a relative server URL.
- EF reports no pending model changes after both migrations.
- Idempotent SQL migration script generated successfully through `AlphaAccountAndStoreMetadata`.
- `git diff --check` passes.

The default test runner initially failed in the sandbox because it requires a local socket. Successful runs used the approved external test-runner execution. Restore used the local package cache because network access is restricted. NU1603 cache fallback warnings remain: declared `System.Security.Cryptography.Pkcs` 10.0.13 resolved to cached 10.0.14; Microsoft.NET.Test.Sdk 17.14.1 resolved to 18.10.1; xunit.runner.visualstudio 3.1.4 resolved to 4.0.0. No unrelated package declarations were upgraded. The only added dependency is the test-only EF InMemory provider 10.0.12. Perform a normal NuGet restore in CI and verify the declared dependency graph before release. EF CLI 10.0.12 also reports that the project's EF runtime is 10.0.14; model/script generation completed despite that warning.

## Commands executed

```sh
dotnet restore UnifiedPOS.slnx --source /Users/integrationxperts/.nuget/packages -p:NuGetAudit=false -p:BuildInParallel=false -m:1 --disable-build-servers
dotnet build UnifiedPOS.slnx --no-restore --disable-build-servers -m:1 -p:UseSharedCompilation=false
dotnet test UnifiedPOS.Tests/UnifiedPOS.Tests.csproj --no-restore --disable-build-servers -m:1 -p:UseSharedCompilation=false
```

Using the installed EF tool with its correct DOTNET_ROOT:

```sh
dotnet-ef migrations has-pending-model-changes --project UnifiedPOS.Infrastructure --startup-project UnifiedPOS.Infrastructure --no-build
dotnet-ef migrations script ProductReviewLifecycle AlphaAccountAndStoreMetadata --project UnifiedPOS.Infrastructure --startup-project UnifiedPOS.Infrastructure --no-build --idempotent --output UnifiedPOS.Infrastructure/Databases/Migrations/FrontendAlpha.sql
```

The HTTP smoke harness started the built API with an ephemeral localhost URL, an ephemeral JWT test key, bootstrap disabled and a nonconnecting export-only connection configuration; requested `/health`, `/openapi/v1.json`, `/api/v1/alpha/context` and `/api/v1/alpha/organizations`; checked response schemas/status/cache headers; exported OpenAPI; and stopped the process.

To run relational verification, set `POS_TEST_SQLSERVER` through secure test configuration to a disposable SQL Server with create/drop database privileges and run the same test command. The test overrides Initial Catalog with `UnifiedPOS_AlphaTest_<random UUID>` and deletes only that generated database. Never point test infrastructure at a production database environment.

## What tests cover

`AlphaWorkflowTests.cs` tests role and cross-organization boundaries, explicit selected store and multi-store origin restrictions, ownership and current register scope, assignment removal for details/summaries/retries, many-to-many cashier replacement, session expiry/revocation/logout, secure password responses and credential-sensitive idempotency, normalized/exact/similar product conflicts, Pending versus manager review, bounded amount validation, draft create/autosave/stale revision, concurrent persistence tokens, explicit and repeated completion, no generated payments/inventory/legacy sale side effects, tombstones, completed parent/line immutability and currency-separated draft/completed reporting. Existing architecture, JWT contract, bootstrap and entity-tracking tests continue to pass.

## Release limits

The database migration installation is now verified, but the separate SQL Server concurrency/rollback integration suite remains unexecuted. Run the relational test, review the idempotent migration script against a restored database, resolve existing name/provenance conflicts, and run the explicit catalog name-normalization maintenance command with writers stopped. Both alpha migrations have been applied to the user-configured UnifiedPOS database; its environment classification was not specified. Catalog name normalization has not been run. The frontend still needs its documented integration changes. The remaining product contracts are listed in `ALPHA_FRONTEND_HANDOVER.md`; local completion does not imply authoritative tax, stock, receipts, synchronization or gateway processing.

## Changed files

The changes retain controller -> service -> repository -> database layering. The new alpha workflow uses additive tables and existing transaction/session infrastructure; it does not repurpose inventory-backed legacy sales.

- `README.md`
- `UnifiedPOS.API/Controllers/AlphaController.cs`
- `UnifiedPOS.API/Controllers/OrganizationsController.cs`
- `UnifiedPOS.API/Controllers/UsersController.cs`
- `UnifiedPOS.API/Infrastructure/ApiCacheMiddleware.cs`
- `UnifiedPOS.API/Infrastructure/ApiExceptionHandler.cs`
- `UnifiedPOS.API/Infrastructure/SessionValidationMiddleware.cs`
- `UnifiedPOS.API/Program.cs`
- `UnifiedPOS.Application/ApplicationLayer.cs`
- `UnifiedPOS.Application/Common/OperationHash.cs`
- `UnifiedPOS.Application/Common/ProductConflictException.cs`
- `UnifiedPOS.Application/DTOs/AlphaDTO.cs`
- `UnifiedPOS.Application/DTOs/OrganizationDTO.cs`
- `UnifiedPOS.Application/Interfaces/RepositoryInterface/IAlphaRepository.cs`
- `UnifiedPOS.Application/Interfaces/RepositoryInterface/IUnitOfWork.cs`
- `UnifiedPOS.Application/Interfaces/ServiceInterface/IAlphaService.cs`
- `UnifiedPOS.Application/Services/AlphaService.Administration.cs`
- `UnifiedPOS.Application/Services/AlphaService.Catalog.cs`
- `UnifiedPOS.Application/Services/AlphaService.Drafts.cs`
- `UnifiedPOS.Application/Services/AlphaService.cs`
- `UnifiedPOS.Application/Services/AuthService.cs`
- `UnifiedPOS.Application/Services/CatalogService.cs`
- `UnifiedPOS.Application/Services/OrganizationService.cs`
- `UnifiedPOS.Application/Services/ReportService.cs`
- `UnifiedPOS.Application/Services/SalesService.cs`
- `UnifiedPOS.Application/Services/ServiceBase.cs`
- `UnifiedPOS.Application/Services/UserService.cs`
- `UnifiedPOS.Domain/Entities/CheckoutDraft.cs`
- `UnifiedPOS.Domain/Entities/CheckoutDraftLine.cs`
- `UnifiedPOS.Domain/Entities/Location.cs`
- `UnifiedPOS.Domain/Entities/Product.cs`
- `UnifiedPOS.Domain/Entities/Session.cs`
- `UnifiedPOS.Domain/Entities/User.cs`
- `UnifiedPOS.Domain/Enums/UserRole.cs`
- `UnifiedPOS.Infrastructure/Bootstrap/BootstrapOptions.cs`
- `UnifiedPOS.Infrastructure/Bootstrap/CatalogNameNormalizer.cs`
- `UnifiedPOS.Infrastructure/Bootstrap/OwnerProvisioner.cs`
- `UnifiedPOS.Infrastructure/Databases/Migrations/20261130104656_FrontendAlpha.Designer.cs`
- `UnifiedPOS.Infrastructure/Databases/Migrations/20261130104656_FrontendAlpha.cs`
- `UnifiedPOS.Infrastructure/Databases/Migrations/20261130105259_AlphaAccountAndStoreMetadata.Designer.cs`
- `UnifiedPOS.Infrastructure/Databases/Migrations/20261130105259_AlphaAccountAndStoreMetadata.cs`
- `UnifiedPOS.Infrastructure/Databases/Migrations/FrontendAlpha.sql`
- `UnifiedPOS.Infrastructure/Databases/Migrations/POSContextModelSnapshot.cs`
- `UnifiedPOS.Infrastructure/Databases/POSContext.cs`
- `UnifiedPOS.Infrastructure/Repositories/AlphaRepository.Inspection.cs`
- `UnifiedPOS.Infrastructure/Repositories/AlphaRepository.cs`
- `UnifiedPOS.Infrastructure/UnitOfWork.cs`
- `UnifiedPOS.Tests/AlphaWorkflowTests.cs`
- `UnifiedPOS.Tests/ApiContractTests.cs`
- `UnifiedPOS.Tests/ArchitectureTests.cs`
- `UnifiedPOS.Tests/UnifiedPOS.Tests.csproj`
- `docs/ALPHA_API.md`
- `docs/ALPHA_API_AUDIT.md`
- `docs/ALPHA_FRONTEND_HANDOVER.md`
- `docs/ALPHA_VALIDATION.md`
- `docs/HANDOVER.md`
- `docs/openapi.json`

## Authorized database application

On 2026-11-30, the user supplied the target connection and authorized applying migrations. The connection is stored only in the Git-ignored `UnifiedPOS.API/appsettings.Development.json`, with owner-only filesystem permissions. No credentials are included in this report or tracked configuration.

The existing database had all four earlier migrations applied. Ran `dotnet-ef database update AlphaAccountAndStoreMetadata`, then queried `dotnet-ef migrations list` again. Both `20261130104656_FrontendAlpha` and `20261130105259_AlphaAccountAndStoreMetadata` are applied; no pending migrations remain. The database was not recreated. The separate catalog normalization maintenance command was not executed.

## Store location media verification (2026-12-02)

Implemented additive store Maps metadata and multi-image upload/download/deletion
in `AlphaController`, alpha DTOs/interfaces and `AlphaService.StoreMedia.cs`;
existing alpha administration projections now include metadata. `Location`,
`StoreLocationImage` and `StoreImageFile`, `POSContext`, `AlphaRepository`,
`IStoreImageStorage`, `DatabaseStoreImageStorage` and UnitOfWork provide scoped,
transactional binary-file persistence without JSON/base64 or filesystem writes.
The new migration, designer, snapshot and idempotent SQL script are included.
`AlphaStoreMediaTests.cs` adds actual decoder, URL, scope, persistence, retries,
delete, batch/count limits and failure coverage; fixture and architecture checks
include the new cached storage accessor. Alpha API, frontend handover and OpenAPI
were updated. Product approval, synchronization, payments and frontend source
were not changed.

Executed:

```sh
dotnet restore UnifiedPOS.slnx --disable-parallel
dotnet test UnifiedPOS.Tests --no-restore --disable-build-servers -m:1
dotnet build UnifiedPOS.slnx --no-restore --disable-build-servers -m:1
dotnet build UnifiedPOS.API --configuration Release --no-restore --disable-build-servers -m:1
DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec /Users/integrationxperts/.dotnet/tools/dotnet-ef migrations script AlphaStoreTax AlphaStoreLocationMedia --project UnifiedPOS.Infrastructure --startup-project UnifiedPOS.Infrastructure --no-build --idempotent --output UnifiedPOS.Infrastructure/Databases/Migrations/AlphaStoreLocationMedia.sql
git diff --check
```

Full test suite: **121 passed, 5 skipped, 0 failed**. SQL Server tests (including
new post-SaveChanges/pre-commit upload/deletion rollback coverage) were skipped
because `POS_TEST_SQLSERVER` is not configured. InMemory results do not establish
SQL Server locking, constraints or transaction rollback. Run against a disposable
SQL Server before rollout. Debug solution build succeeds with a Six Labors
license warning. **Release build was attempted and fails because a valid Six
Labors license is absent**. Configure the license as described in ALPHA_API.md;
this is an outstanding deployment prerequisite, not a passing Release build.

Temporary localhost HTTP smoke passed: bootstrap disabled; ephemeral JWT signing
key and nonconnecting export-only database configuration; health and OpenAPI
reachable; new upload documented as multipart; binary image route present;
anonymous image request returned 401 ProblemDetails and no-store headers.
Exported `docs/openapi.json`; server stopped afterward. No deployed database was
modified and no migration was applied. Before deployment, review/apply migration
`20261202155533_AlphaStoreLocationMedia`, configure proxy/temp storage limits,
secure the Release license and plan database capacity/backups for binary files.

### Subsequent authorized migration application (2026-12-02)

On explicit user authorization, applied migrations to the database configured by
the API development user secrets (credentials were not displayed). Preflight
history showed both `20261201194257_AlphaStoreTax` and
`20261202155533_AlphaStoreLocationMedia` pending. EF applied both in dependency
order using `database update 20261202155533_AlphaStoreLocationMedia`. A subsequent
`migrations list` confirmed all migrations applied and none pending. Other
deployment environments still require their own migration rollout. This does
not resolve the Release license requirement or execute the disposable-SQL-Server
test suite.

## PlatformAdmin administrative permission extension (2026-12-02)

Explicit user authorization supersedes the previous platform read-only policy
for the administrative/catalog actions in ALPHA_API.md. PlatformAdmin now manages
target-tenant stores/tax/Maps/images, registers, tenant accounts (roles 0–3),
assignments, catalog creation, existing pending reviews and eligible Pending
product deletion. Tenant scope and cashier/financial restrictions remain intact.
Audits use the target tenant/store and real actor; operation identity remains
bound to the real actor and target/payload. No impersonation or claim rewriting.

Files changed for this extension (earlier media work remains in the workspace):

- Application: `AlphaService.cs`, `.Administration.cs`, `.Catalog.cs`,
  `.StoreMedia.cs`, `CatalogService.cs`, `Roles.cs`, `CatalogDTO.cs`,
  `ICatalogService.cs`.
- API: `CatalogController.cs`, `SessionValidationMiddleware.cs`, `Program.cs`.
  Only legacy review-queue GET and product-review POST receive a platform
  middleware exception; unrelated legacy/financial routes remain blocked.
- Tests: `PlatformAdministrationTests.cs`, relevant alpha/media/tax persona
  regressions and `ApiContractTests.cs` updated for the explicit policy change.
- Contracts: ALPHA_API.md, ALPHA_FRONTEND_HANDOVER.md, ALPHA_API_AUDIT.md and
  OpenAPI snapshot updated with role matrix, exact routes/bodies/responses,
  target-scope rules and frontend controls.

Executed:

```sh
dotnet test UnifiedPOS.Tests --no-restore --disable-build-servers -m:1
dotnet build UnifiedPOS.slnx --no-restore --disable-build-servers -m:1
DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec /Users/integrationxperts/.dotnet/tools/dotnet-ef migrations has-pending-model-changes --project UnifiedPOS.Infrastructure --startup-project UnifiedPOS.Infrastructure --no-build
git diff --check
```

Final tests: **138 passed, 5 skipped, 0 failed**. The five SQL Server tests remain
skipped because `POS_TEST_SQLSERVER` is not configured; InMemory tests do not prove
relational locking/rollback. Positive and negative coverage includes two-tenant
store/tax/media/register/account/product management; cross-tenant nested records,
store and register/cashier assignments; real cashier submissions reviewed across
two tenants without synchronization; product dependency/Synced deletion blocks;
self/role-4 account protection; target audit attribution; replay and changed
scope/credentials; revoked sessions and target-session revocation; and denied
cashier, inventory, legacy product editing, merge and financial routes.

Debug solution build passed with the existing ImageSharp license warning.
Release was not re-run for this permission-only extension; the previously
verified missing Six Labors license remains a Release deployment blocker.
EF reports no changes to the model since the last migration. No new migration
or new runtime configuration is needed. No production database changes, data
resets or service deployments were performed for this extension.

A temporary bootstrap-disabled localhost API smoke passed health/OpenAPI checks,
review queue organizationId query/schema, legacy review response schema, multipart
image route and anonymous image 401/private no-store behavior. It used ephemeral
JWT settings and a nonconnecting export-only database setting, exported OpenAPI,
and was stopped afterward. The existing long-running local backend was not
restarted by this extension; restart it to load the newly built permissions
before frontend verification.

## Hierarchical organization administration (2026-12-03)

Implemented Owner/Admin own-organization descriptive updates, register CRUD,
Manager/Cashier creation/deletion and assignment replacement, register cashier
memberships, alpha product creation and eligible Pending deletion at the service
layer. Store/tax/Maps/media rights and PlatformAdmin cross-organization rights
remain in place. Owner/Admin require neither store assignments nor a selected
store. Manager mutations/replays still require a live selected assigned active
store. Tenant account escalation is forbidden. Cashiers require exactly one
store on assignment replacement; zero registers is permitted.

Catalog review now validates live sessions on tenant retries as well as platform
retries. Review reasons, organization/origin relationships and audit attribution
remain enforced. Alpha ProductView list/detail/lookup returns reviewStatus from
persisted review metadata, independently of syncStatus and queue absence. No
migration or historical-data rewrite is introduced.

Files changed for this extension (existing uncommitted platform/media work was
preserved):

- `UnifiedPOS.Application/Services/AlphaService.cs`
- `UnifiedPOS.Application/Services/AlphaService.Administration.cs`
- `UnifiedPOS.Application/Services/AlphaService.Catalog.cs`
- `UnifiedPOS.Application/Services/CatalogService.cs`
- `UnifiedPOS.Application/Services/ServiceBase.cs`
- `UnifiedPOS.Application/Services/OrganizationService.cs`
- `UnifiedPOS.Application/Services/UserService.cs`
- `UnifiedPOS.Application/DTOs/AlphaDTO.cs`
- `UnifiedPOS.API/Controllers/AlphaController.cs`
- `UnifiedPOS.API/Program.cs`
- `UnifiedPOS.Tests/AlphaWorkflowTests.cs`
- `UnifiedPOS.Tests/OrganizationAdministrationTests.cs` (new)
- `docs/ALPHA_API.md`, `docs/ALPHA_FRONTEND_HANDOVER.md`,
  `docs/ALPHA_API_AUDIT.md`, `docs/ALPHA_VALIDATION.md`, `docs/openapi.json`

Commands executed:

```sh
dotnet test UnifiedPOS.Tests --no-restore --disable-build-servers -m:1
dotnet build UnifiedPOS.slnx --no-restore --disable-build-servers -m:1
dotnet build UnifiedPOS.API --configuration Release --no-restore --disable-build-servers -m:1
git diff --check
```

Final suite: **151 passed, 6 skipped, 0 failed**. The test runner initially could
not bind its local communication socket in the sandbox; it was rerun with the
required permission. An existing test expecting the old org-admin prohibition
was updated to assert the newly requested permissions. New tests cover both
Owner and Admin, two stores, cross-tenant and nested mismatches, account-role
protection, assignment/session revocation, actual actor/target audits, retries
and changed scope, pending/approved/rejected/not-required response states,
unchanged synchronization state, deletion dependencies and Synced protection,
legacy route compatibility, manager live-store requirements, and denied cashier
quote/save/completion by organization admins. Existing tax/media/platform and
immutable-sale tests also ran successfully.

All six relational tests skipped because `POS_TEST_SQLSERVER` is unset:

- `NewDatabaseSeedsDefaultPlatformPasswordWithoutResettingExistingAccounts`
- `TaxMigrationPreservesHistoricalTotalsAndEnforcesDatabaseConstraints`
- `RelationalQuoteSaveAndTaxChangeRequireReview`
- `SqlServerMigrationConcurrentCompletionConstraintsAndRollback`
- `StoreImageTransactionRollsBackFilesMetadataAndRetryRecordOnDatabaseFailure`
- `RelationalOrganizationAdministrationPreservesHierarchyAndReviewProjection`

The new relational test creates only a generated `UnifiedPOS_HierarchyTest_<UUID>`
database and deletes that generated database in finally. Run the suite with a
securely configured disposable SQL Server connection with create/drop rights.
InMemory tests do not prove SQL Server query translation, constraints, locking
or transaction rollback.

Debug solution build **passed** with the existing ImageSharp license warning.
Release API build **failed** because the existing SixLabors.ImageSharp 3.2.0
package has no configured Six Labors license. Configure its required license
before a Release build/deployment; this task does not claim production readiness.
No dependencies were added or upgraded.

A temporary bootstrap-disabled localhost API exported OpenAPI (**85 paths**)
and passed health, ProductView.reviewStatus schema, review queue organizationId,
multipart upload, anonymous alpha/image 401, and private/no-store cache checks.
It used an ephemeral signing key and a nonconnecting export-only database
configuration and stopped afterward. The exported servers URL is relative `/`.
No production data was reset, no migration was applied, no frontend source was
changed and no service was deployed. Existing alpha/tax/media schema and media
storage/proxy dependencies remain required in each deployment environment.

Legacy tenant review and register-write action key names are preserved, but their
new live scope fingerprint can conflict with pre-upgrade operation entries.
After checking the persisted result, use a fresh key for a new intended write;
do not blindly resubmit account/product creation under new keys.

## Organization category directory (2026-12-04)

Implemented GET `/api/v1/alpha/organizations/{organizationId}/categories` using
existing Category storage, alpha pagination/validation/envelopes and catalog
assignment rules. No product save, transaction, schema or frontend changes.
Generated `docs/openapi.json` from a temporary localhost API with bootstrap
explicitly disabled and an export-only, nonconnecting database configuration;
the new route returned 401 ProblemDetails without authentication. Stopped the
API after export. No migrations or deployed database operations were performed.

Checks executed:

- `dotnet restore UnifiedPOS.slnx --source /Users/integrationxperts/.nuget/packages -p:NuGetAudit=false -p:BuildInParallel=false -m:1 --disable-build-servers`
- `dotnet build UnifiedPOS.slnx --no-restore --disable-build-servers -m:1`
- `dotnet test UnifiedPOS.Tests --no-restore --disable-build-servers -m:1`
- `git diff --check`

Build passed with zero warnings/errors. Tests: 179 passed, 8 skipped, 0 failed.
New tests cover all five roles, foreign-tenant denial and filtering, missing
platform target, Manager store selection, inactive stores and removed
assignments, case-insensitive search and empty/no-match search, page boundaries,
repeatable name ordering and ID tie-breaking, unused categories, read-only
category tracking and standard query validation limits. Initial stale NuGet
assets caused missing SkiaSharp compilation errors; refreshing existing package
assets resolved them without dependency changes. Tests required permission to
open the test runner's localhost communication socket. The eight existing
SQL Server tests remain skipped because POS_TEST_SQLSERVER was not configured;
this run does not establish relational concurrency behavior. Existing atomic
product category reuse/creation code was left unchanged.

## Endpoint usage and retirement audit (2026-12-04)

See [ALPHA_ENDPOINT_INVENTORY.md](ALPHA_ENDPOINT_INVENTORY.md) for all 100
controller/health method-path operations plus schema/UI and deployment image
routes, persona traces, direct/dormant callers and required consumer decisions.
No endpoints, services, DTOs or database artifacts were removed. Legacy script
consumers and unknown external/operational consumers prevent confirmed-safe
removal. Runtime behavior is unchanged; Program's OpenAPI description now
explains alpha versus retained compatibility routes. Generated OpenAPI preserves
all 100 operations, including the category API from the preceding change.

Executed checks:

- `dotnet build UnifiedPOS.slnx --no-restore --disable-build-servers -m:1`:
  passed, zero warnings/errors (including after schema regeneration).
- `dotnet test UnifiedPOS.Tests --no-restore --disable-build-servers -m:1`:
  221 passed, 8 skipped, 0 failed. The added 42 cases preserve supported
  frontend/auth/category methods/paths and controller/OpenAPI agreement.
- `dotnet test UnifiedPOS.Tests --no-build --no-restore --disable-build-servers -m:1 --filter FullyQualifiedName~SupportedAlphaContractTests`:
  42 passed after regenerating and re-embedding OpenAPI.
- `node scripts/audit-alpha-compatibility.mjs`: 27 frontend allowlist patterns,
  34 method/pattern pairs, 37 backend operation templates, zero missing;
  separate login/refresh/logout all present. Category GET exists in the backend
  but is not yet frontend-allowlisted. Comparison is read-only and local.
- From frontend root, `node --import tsx --test src/features/api/routes.test.ts`:
  six existing allowlist/origin/route tests passed. No frontend files were
  changed; its working-tree status remained identical before/after checks.
- Temporary localhost API (bootstrap disabled; export-only nonconnecting SQL
  configuration): schema export passed with the exact same operation set,
  `/health` returned 200, anonymous alpha context returned 401 ProblemDetails
  with no-store. The process was stopped in a finally block.
- `git diff --check`: passed.

Socket-enabled test/API execution required sandbox escalation; no credentials
were used and no database was contacted by the export smoke check. SQL Server
integration tests remain skipped without POS_TEST_SQLSERVER. Static route and
existing unit/InMemory behavior evidence does not establish production client
absence, deployed-version compatibility or authenticated live SQL acceptance.
The legacy direct acceptance runner and alpha live mutation runners were read,
not executed. No payment, inventory or offline replay operation was added or run.

Audit files: docs/ALPHA_ENDPOINT_INVENTORY.md, docs/ALPHA_API_AUDIT.md,
ALPHA_API.md, ALPHA_FRONTEND_HANDOVER.md, ALPHA_VALIDATION.md, docs/openapi.json,
README.md; scripts/audit-alpha-compatibility.mjs;
UnifiedPOS.Tests/SupportedAlphaContractTests.cs and its embedded snapshot resource
in the test project; UnifiedPOS.API/Program.cs schema description. All category
implementation files from the preceding task remain present and unchanged by
the endpoint audit.

## Organization discount configuration (2026-12-04)

Implemented configuration management only, as specified by the pasted backend
request and the current sibling frontend preview. Full DTO/API/default/error,
lifecycle/readiness, decimal-string mapping and frontend handover:
[ALPHA_DISCOUNTS.md](ALPHA_DISCOUNTS.md). No frontend source, checkout/quote/draft/
completion implementation, operational data or existing migration was changed.
The model snapshot changed for the new additive migration.

Changes:

- Nine PlatformAdmin-only organization-scoped alpha endpoints for directory,
  detail, create/full replacement, explicit configuration lifecycle, versions,
  independent global exclusion read/replacement and policy history.
- Twenty discriminated benefit DTOs with strict integer money/basis points,
  bounded optional rules, explicit-offset schedules and field-specific errors.
- Configuration and policy revisions, immutable version snapshots, audit events,
  existing serializable/idempotency handling and tenant-composite reference FKs.
  Archive is terminal; execution is always false and integration blockers are
  machine-readable. No redemption/eligibility/allocation execution exists.
- Existing product/store deletion preflights now recognize current discount
  references; the pre-existing atomic whole-organization purge includes the new
  dependent tables. Neither deletion nor purge was run against operational data.
- Generated migration `20261203220348_AlphaDiscountConfiguration` and idempotent
  `UnifiedPOS.Infrastructure/Databases/Migrations/AlphaDiscountConfiguration.sql`.
  Up adds five tables, tenant alternate keys, constraints/indexes and revision
  tokens. Down refuses to drop populated discount tables. No migration applied.

Executed checks:

```sh
dotnet build UnifiedPOS.slnx --no-restore --disable-build-servers -m:1
dotnet build UnifiedPOS.API --configuration Release --no-restore --disable-build-servers -m:1
dotnet test UnifiedPOS.Tests --no-restore --disable-build-servers -m:1
env DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec /Users/integrationxperts/.dotnet/tools/dotnet-ef migrations has-pending-model-changes --project UnifiedPOS.Infrastructure --startup-project UnifiedPOS.Infrastructure --no-build
env DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec /Users/integrationxperts/.dotnet/tools/dotnet-ef migrations script AlphaStoreLocationMedia AlphaDiscountConfiguration --project UnifiedPOS.Infrastructure --startup-project UnifiedPOS.Infrastructure --no-build --idempotent --output UnifiedPOS.Infrastructure/Databases/Migrations/AlphaDiscountConfiguration.sql
node scripts/audit-alpha-compatibility.mjs
git diff --check
```

Results:

- Debug solution and Release API builds passed, zero warnings/errors.
- Full suite: **287 passed, 9 skipped, 0 failed (296 total)**. Initial failures in
  new tests were assertion setup issues: exact base-exception assertions did
  not admit FieldValidationException, and a deletion test loaded required
  historical dependents before testing the parent persistence guard. Corrected
  those new test assertions/fixtures and reran the full suite successfully.
- Tests cover all 20 typed benefits through validation/serialization/persistence,
  all tenant-role denials plus HTTP PlatformAdmin metadata, explicit target
  organizations/foreign references, defaults/removal of optional rules/reward
  references, global policy independence/precedence/history, currency/money/
  percentages, tier bounds/order, coupons, schedules, idempotency/revisions,
  archival/immutability, search/pagination and unchanged cashier quote totals/
  draft completion with persisted discount configuration/global exclusions.
- No pending EF model changes. EF CLI 10.0.12 warns that runtime is 10.0.14; no
  unrelated package/tool upgrade was made.
- Generated OpenAPI has **109 controller/health operations**, nine additions,
  all 20 benefit discriminator mappings, strict nullable numeric schemas and
  explicit-offset schedule descriptions. Export comparison against HEAD found
  **every prior method/path contract and every prior DTO schema unchanged**.
- Temporary localhost API ran with bootstrap disabled, ephemeral export-only JWT
  settings and a nonconnecting export SQL configuration. Anonymous discount and
  global-policy GETs returned 401 ProblemDetails/no-store. The API was stopped
  in a finally block. No authenticated operational write or database access
  occurred during schema export.
- Current frontend compatibility: 28 allowlist patterns, 35 pattern/method pairs,
  38 matching backend operation templates, zero missing; dedicated login,
  refresh/logout preserved. Category GET is now adopted by the inspected
  frontend. Discount management is still an unsaved preview and needs a separate
  frontend integration using the documented mapping. Frontend git status clean.
- Diff whitespace check passed. No financial acceptance runner was executed.

Limitations/rollout: POS_TEST_SQLSERVER is not configured, so the nine SQL Server
integration tests were skipped. The new relational test targets a generated
`UnifiedPOS_DiscountTest_*` database and covers migration, concurrent revision
writers, foreign-reference/product-deletion constraints, immutable history and
atomic tenant purge. These behaviors were not established against SQL Server in
this run; unit/InMemory/model tests do not substitute for it. Apply/review the
migration and run disposable SQL checks before enabling frontend management.
The currently running development API/database was not restarted or migrated by
this feature. All configurations remain non-executable until separately approved
application, eligibility and integration work exists.

Main implementation files: AlphaController.Discounts.cs; DiscountDTO.cs;
FieldValidationException.cs and ApiExceptionHandler.cs; AlphaService.Discounts.cs;
DiscountValidation.cs/DiscountTargeting.cs; five Discount* domain entities;
POSContext.Discounts.cs and persistence guard; AlphaRepository.Discounts.cs,
repository/service interfaces, dependency preflights and organization cleanup;
new migration/designer/snapshot/SQL; DiscountConfigurationTests.cs,
DiscountValidationTests.cs, DiscountRelationalTests.cs and supported contract
regressions. API/handover/inventory/OpenAPI and this validation log were updated.

## Discount migration applied to local and remote (2026-12-04)

On the user's subsequent explicit instruction to apply the migration to both
configured environments, applied `20261203220348_AlphaDiscountConfiguration` to:

| Target | Server | Database | Verified result |
|---|---|---|---|
| Local | 127.0.0.1:1433 | UnifiedPOS | Migration recorded, five discount tables present, no pending migrations |
| Remote | 103.86.53.213:35536 | UnifiedPOS | Migration recorded, five discount tables present, no pending migrations |

Before application, both databases had
`20261202155533_AlphaStoreLocationMedia` as the last applied migration and only
the discount migration pending. Built Infrastructure and a temporary migration
runner, using the same Infrastructure configuration and EF migrator. The runner
refused unexpected migration plans and migrated only through the named target.
Local application and verification completed before remote application.

Started the preserved local Colima loyalty VM and existing
tristar-loyalty-local-sqlserver-1 container; existing data/volumes were retained.
The initial remote configured credentials were rejected; the user supplied an
explicit remote connection source for this operation. It was used only in the
migration process environment, not saved in repository/app configuration or
this report. Existing local API credentials connected after SQL Server became
ready. No credentials were extracted from container environment or reset.

Both migration operations returned success and were verified against EF history
and the five expected sys.tables entries. No database reset, business-record
purge, financial operation, bootstrap or application deployment/restart was
performed. This supersedes the implementation-time "not applied" status above;
the nine skipped disposable-SQL integration tests remain a separate limitation.

## Local API switched to remote database (2026-12-04)

On explicit user instruction, changed the API appsettings POSConnection target
to remote SQL Server 103.86.53.213:35536, database UnifiedPOS. The supplied
credentials were saved only in the API's existing User Secrets credential keys;
no password was added to repository configuration or this report. Development
configuration has no overriding connection string.

The migration runner connected with this configuration and confirmed
20261203220348_AlphaDiscountConfiguration is already the last applied migration,
with no pending migrations; no additional schema operation was necessary.
API build passed with zero warnings/errors and diff checks passed. Started the
local API at http://127.0.0.1:57989 in Development with bootstrap explicitly
disabled. Health returned 200 and anonymous alpha context 401. Health is only
liveness; the separate SQL migration-history connection established remote
database connectivity. No business mutations or frontend edits were performed.
