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
