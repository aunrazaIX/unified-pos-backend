using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Infrastructure;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static string Key() => Guid.NewGuid().ToString();

    [Fact]
    public async Task PlatformOrganizationDirectoryExcludesHomeBeforePaginationAndSearch()
    {
        using var f = await Fixture.Create();
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        var result = await service.OrganizationsAsync(new Pagination { PageSize = 1 }, default);
        var page = Assert.IsType<DataListResponse<OrganizationView>>(result.data);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal(f.Actor.OrganizationId, Assert.Single(page.Items).Id);

        var search = await service.OrganizationsAsync(new Pagination { SearchString = "Other" }, default);
        var searched = Assert.IsType<DataListResponse<OrganizationView>>(search.data);
        Assert.Empty(searched.Items);
        Assert.Equal(0, searched.TotalCount);

        var admin = await f.AddActor(UserRole.Admin);
        var adminResult = await f.For(admin.User, admin.Session).OrganizationsAsync(new Pagination(), default);
        var adminPage = Assert.IsType<DataListResponse<OrganizationView>>(adminResult.data);
        Assert.Equal(f.Actor.OrganizationId, Assert.Single(adminPage.Items).Id);
        Assert.Equal(1, adminPage.TotalCount);
    }

    [Theory]
    [InlineData("Café - Beans", "beans cafe")]
    [InlineData("  Whole\tMilk  ", "milk whole")]
    [InlineData("Green-Tea", "TEA GREEN")]
    public void NamesNormalizeLikeFrontend(string first, string second) => Assert.Equal(AlphaService.NormalizeName(first), AlphaService.NormalizeName(second));

    [Theory]
    [InlineData(-1, 1, 0)]
    [InlineData(100, 0, 0)]
    [InlineData(100, 1000, 100000)]
    [InlineData(100, 1, 99)]
    [InlineData(10000000000L, 2, 10000000000L)]
    public void InvalidAmountsAndQuantitiesAreRejected(long price, int quantity, long allocation)
    {
        var model = new DraftInput { Currency = "PKR", Lines = [new() { ProductId = Guid.NewGuid(), Quantity = quantity, UnitPriceCents = price }], PlannedCashCents = allocation };
        Assert.Equal(400, Assert.Throws<PosException>(() => AlphaService.ValidateDraft(model)).StatusCode);
    }

    [Fact]
    public async Task AutosaveRejectsStaleRevisionAndReturnsServerCalculatedEstimate()
    {
        using var f = await Fixture.Create();
        var id = Guid.NewGuid();
        var view = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, f.Input(), Key(), default)).data);
        Assert.Equal(250, view.TotalCents);
        Assert.Equal(1, view.Revision);
        Assert.Equal(AlphaService.CatalogCalculationBasis, view.CalculationBasis);
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, f.Input(), Key(), default));
        var next = f.Input(); next.ExpectedRevision = 1;
        Assert.Equal(2, Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, next, Key(), default)).data).Revision);
    }

    [Fact]
    public async Task OnlyExplicitCompletionCompletesAndRetriesNeverDuplicate()
    {
        using var f = await Fixture.Create();
        var id = Guid.NewGuid(); var key = Key();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        Assert.Null((await f.Context.Set<CheckoutDraft>().SingleAsync()).CompletedOn);
        var input = new CompleteDraftInput { ExpectedRevision = 1 };
        var completed = Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(id, input, key, default)).data);
        Assert.Equal("completed", completed.Status);
        Assert.Equal("not-processed", completed.PaymentStatus);
        await f.Service.CompleteDraftAsync(id, input, key, default);
        await f.Service.CompleteDraftAsync(id, input, Key(), default);
        Assert.Equal(1, await f.Context.Set<CheckoutDraft>().CountAsync());
        Assert.Equal(0, await f.Context.Set<Sale>().CountAsync());
        Assert.Equal(0, await f.Context.Set<Payment>().CountAsync());
        Assert.False(await f.Context.Set<StoreStock>().AnyAsync());
        Assert.False(await f.Context.Set<StockMovement>().AnyAsync());
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, f.Input(), Key(), default));
        await AssertStatus(409, () => f.Service.DeleteDraftAsync(id, input, Key(), default));
        var drafts = Assert.IsType<DataListResponse<DraftView>>((await f.Service.DraftsAsync(f.Actor.OrganizationId, null, false, new(), default)).data);
        Assert.Empty(drafts.Items);
        Assert.Single(Assert.IsType<DataListResponse<DraftView>>((await f.Service.DraftsAsync(f.Actor.OrganizationId, null, true, new(), default)).data).Items);
    }

    [Fact]
    public async Task DeletedDraftCannotBeResurrectedByDelayedCreate()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        await f.Service.DeleteDraftAsync(id, new() { ExpectedRevision = 1 }, Key(), default);
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, f.Input(), Key(), default));
        await AssertStatus(403, () => f.Service.InspectDraftAsync(id, default));
    }

    [Fact]
    public async Task CashiersCannotInspectOthersDraftsOrUseUnassignedRegisters()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        f.Context.ChangeTracker.Clear();
        var other = new User { OrganizationId = f.Actor.OrganizationId, Role = UserRole.Cashier, NormalizedUserName = "OTHER" };
        other.Locations.Add(new() { UserId = other.Id, LocationId = f.Store.Id });
        other.Registers.Add(new() { UserId = other.Id, RegisterId = f.Register.Id });
        var session = new Session { UserId = other.Id, ExpiresOn = DateTime.UtcNow.AddHours(1), RefreshTokenHash = "OTHER" };
        f.Context.AddRange(other, session); await f.Context.SaveChangesAsync();
        var service = f.For(other, session);
        await AssertStatus(403, () => service.InspectDraftAsync(id, default));
        await AssertStatus(403, () => service.CompleteDraftAsync(id, new() { ExpectedRevision = 1 }, Key(), default));
        var bad = f.Input(); bad.RegisterId = Guid.NewGuid();
        await AssertStatus(403, () => f.Service.SaveDraftAsync(Guid.NewGuid(), bad, Key(), default));
    }

    [Fact]
    public async Task AssignmentRemovalAppliesToDetailsSummariesAndIdempotentRetries()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid(); var key = Key();
        await f.Service.SaveDraftAsync(id, f.Input(), key, default);
        f.Context.ChangeTracker.Clear();
        f.Context.Remove(await f.Context.Set<UserRegister>().SingleAsync()); await f.Context.SaveChangesAsync();
        await AssertStatus(403, () => f.Service.InspectDraftAsync(id, default));
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, f.Input(), key, default));
        var activity = Assert.IsType<List<ActivityView>>((await f.Service.ActivityAsync(f.Actor.OrganizationId, null, default)).data);
        Assert.Empty(activity);
    }

    [Fact]
    public async Task PlatformCanInspectOtherOrganizationsAndAdministerStoreRecords()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        Assert.IsType<DraftView>((await service.InspectDraftAsync(id, default)).data);
        Assert.Single(Assert.IsType<DataListResponse<DraftView>>((await service.DraftsAsync(f.Actor.OrganizationId, null, false, new(), default)).data).Items);
        Assert.IsType<RegisterView>((await service.SaveRegisterAsync(f.Store.Id, null, new() { Name = "Platform register" }, Key(), default)).data);
        Assert.IsType<ProductView>((await service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
    }

    [Fact]
    public async Task OrganizationBoundaryAppliesToSummaryAndDetail()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        var other = await f.AddActor(UserRole.Admin, true); var service = f.For(other.User, other.Session);
        await AssertStatus(403, () => service.InspectDraftAsync(id, default));
        await AssertStatus(403, () => service.ActivityAsync(f.Actor.OrganizationId, null, default));
    }

    [Fact]
    public async Task StoreAdminRequiresExplicitCurrentStoreAndLosesRemovedAssignment()
    {
        using var f = await Fixture.Create(); var manager = await f.AddActor(UserRole.Manager);
        var service = f.For(manager.User, manager.Session);
        await AssertStatus(403, () => service.SaveRegisterAsync(f.Store.Id, null, new() { Name = "New" }, Key(), default));
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        await service.SaveRegisterAsync(f.Store.Id, null, new() { Name = "New" }, Key(), default);
        f.Context.ChangeTracker.Clear();
        f.Context.Remove(await f.Context.Set<UserLocation>().SingleAsync(x => x.UserId == manager.User.Id)); await f.Context.SaveChangesAsync();
        await AssertStatus(403, () => service.SaveRegisterAsync(f.Store.Id, null, new() { Name = "Again" }, Key(), default));
    }

    [Fact]
    public async Task NewProductsArePendingAndExactOrSimilarDuplicatesConflict()
    {
        using var f = await Fixture.Create();
        var model = f.ProductInput();
        var created = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(model, Key(), default)).data);
        Assert.Equal("pending", created.SyncStatus);
        Assert.Equal(f.Store.Id, created.StoreId);
        var duplicate = f.ProductInput(); duplicate.Sku = "UNIQUE"; duplicate.Barcode = "UNIQUE"; duplicate.Name = "new product";
        await AssertStatus(409, () => f.Service.CreateProductAsync(duplicate, Key(), default));
        var similar = f.ProductInput(); similar.Name = "New Product Large"; similar.Sku = "LARGE"; similar.Barcode = "LARGE";
        var conflict = await Assert.ThrowsAsync<ProductConflictException>(() => f.Service.CreateProductAsync(similar, Key(), default));
        Assert.NotNull(conflict.SimilarProducts);
        similar.ConfirmedSimilarIds = [created.Id];
        Assert.Equal("pending", Assert.IsType<ProductView>((await f.Service.CreateProductAsync(similar, Key(), default)).data).SyncStatus);
    }

    [Fact]
    public async Task ReviewApprovalDoesNotSynchronizeProduct()
    {
        using var f = await Fixture.Create();
        var created = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        var manager = await f.AddActor(UserRole.Manager);
        await f.For(manager.User, manager.Session).SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        var context = new ActorContext(manager.User, manager.Session);
        var review = new CatalogService(f.UnitOfWork, context);
        await review.ReviewProductAsync(created.Id, new() { Approved = true, Reason = "Verified catalog metadata" }, Key(), default);
        var record = await f.Context.Set<Product>().SingleAsync(x => x.Id == created.Id);
        Assert.False(record.PendingReview);
        Assert.Null(record.SyncedOn);
    }

    [Fact]
    public async Task ActivityKeepsCurrenciesAndCompletionStatusesSeparate()
    {
        using var f = await Fixture.Create();
        var first = Guid.NewGuid(); await f.Service.SaveDraftAsync(first, f.Input(), Key(), default);
        await f.Service.CompleteDraftAsync(first, new() { ExpectedRevision = 1 }, Key(), default);
        // Only an unpriced product can be sold in another currency, and only as an explicit override.
        var unpriced = new Product { OrganizationId = f.Actor.OrganizationId, CategoryId = f.Product.CategoryId, Name = "Imported", Sku = "IMPORTED" };
        f.Context.Add(unpriced); await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var usd = f.Input(); usd.Currency = "USD";
        usd.Lines = [new() { ProductId = unpriced.Id, Quantity = 2, UnitPriceCents = 125, PriceOverrideReason = "Imported stock" }];
        await f.Service.SaveDraftAsync(Guid.NewGuid(), usd, Key(), default);
        var rows = Assert.IsType<List<ActivityView>>((await f.Service.ActivityAsync(f.Actor.OrganizationId, null, default)).data);
        Assert.Contains(rows, x => x.Currency == "PKR" && x.Completed && x.Count == 1 && x.AmountCents == 250 && x.Quantity == 2);
        Assert.Contains(rows, x => x.Currency == "USD" && !x.Completed && x.Count == 1 && x.AmountCents == 250);
    }

    [Fact]
    public async Task PersistenceRejectsChangesAndDeletionOfCompletedSalesAndLines()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = 1 }, Key(), default);
        f.Context.ChangeTracker.Clear();
        var draft = await f.Context.Set<CheckoutDraft>().Include(x => x.Lines).SingleAsync();
        draft.TotalCents = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
        f.Context.ChangeTracker.Clear();
        draft = await f.Context.Set<CheckoutDraft>().Include(x => x.Lines).SingleAsync();
        draft.Lines.Single().Name = "Changed";
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
        f.Context.ChangeTracker.Clear();
        f.Context.Remove(await f.Context.Set<CheckoutDraft>().SingleAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task PendingDeletionRequiresOriginAndCannotRemoveReferencedProduct()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        var manager = await f.AddActor(UserRole.Manager); var service = f.For(manager.User, manager.Session);
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        await AssertStatus(409, () => service.DeleteProductAsync(f.Product.Id, Key(), default));
        await AssertStatus(403, () => f.Service.DeleteProductAsync(f.Product.Id, Key(), default));
    }

    [Fact]
    public async Task ConcurrentAutosaveCannotOverwriteCompletion()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        await using var staleContext = new POSContext(f.Options);
        var stale = await staleContext.Set<CheckoutDraft>().SingleAsync();
        await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = 1 }, Key(), default);
        stale.Currency = "USD"; stale.Revision++;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleContext.SaveChangesAsync());
        f.Context.ChangeTracker.Clear();
        var saved = await f.Context.Set<CheckoutDraft>().SingleAsync();
        Assert.NotNull(saved.CompletedOn); Assert.Equal("PKR", saved.Currency);
    }

    [Fact]
    public async Task SessionMiddlewareRejectsExpiryRevocationAndRemovedSelectedStore()
    {
        using var f = await Fixture.Create();
        var manager = await f.AddActor(UserRole.Manager);
        var session = await f.Context.Set<Session>().SingleAsync(x => x.Id == manager.Session.Id);
        session.SelectedStoreId = f.Store.Id;
        await f.Context.SaveChangesAsync();
        f.Context.Remove(await f.Context.Set<UserLocation>().SingleAsync(x => x.UserId == manager.User.Id)); await f.Context.SaveChangesAsync();
        await CheckSession(401, manager.User, manager.Session);
        session = await f.Context.Set<Session>().SingleAsync(x => x.Id == f.Session.Id);
        session.ExpiresOn = DateTime.UtcNow.AddMinutes(-1); await f.Context.SaveChangesAsync();
        await CheckSession(401, f.Actor, f.Session);
        session.ExpiresOn = DateTime.UtcNow.AddHours(1); session.Revoked = true; await f.Context.SaveChangesAsync();
        await CheckSession(401, f.Actor, f.Session);

        async Task CheckSession(int expected, User user, Session currentSession)
        {
            var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            http.Response.Body = new MemoryStream();
            http.User = new(new System.Security.Claims.ClaimsIdentity(new[] {
                new System.Security.Claims.Claim("sub", user.Id.ToString()), new System.Security.Claims.Claim("org_id", user.OrganizationId.ToString()),
                new System.Security.Claims.Claim("sid", currentSession.Id.ToString()), new System.Security.Claims.Claim("role", user.Role.ToString()) }, "test"));
            var called = false;
            var middleware = new UnifiedPOS.API.Infrastructure.SessionValidationMiddleware(_ => { called = true; return Task.CompletedTask; });
            await middleware.InvokeAsync(http, f.UnitOfWork);
            Assert.False(called); Assert.Equal(expected, http.Response.StatusCode);
        }
    }

    [Fact]
    public async Task PasswordsAreHashedAndAbsentFromAccountResponses()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        var input = new AccountInput { UserName = "newmanager", Password = "a-long-enough-password", Role = UserRole.Manager, StoreIds = [f.Store.Id] };
        var response = await service.CreateAccountAsync(f.Actor.OrganizationId, input, Key(), default);
        var account = Assert.IsType<AccountView>(response.data);
        var user = await f.Context.Set<User>().SingleAsync(x => x.Id == account.Id);
        Assert.NotEqual(input.Password, user.PasswordHash);
        Assert.NotEqual(PasswordVerificationResult.Failed, new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, input.Password));
        var serialized = System.Text.Json.JsonSerializer.Serialize(response);
        Assert.DoesNotContain("Password", serialized); Assert.DoesNotContain(user.PasswordHash, serialized); Assert.DoesNotContain(input.Password, serialized);
    }

    [SqlServerFact]
    public async Task SqlServerMigrationConcurrentCompletionConstraintsAndRollback()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
        { InitialCatalog = "UnifiedPOS_AlphaTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        await using var cleanup = new POSContext(options);
        try
        {
            using var f = await Fixture.Create(options);
            var id = Guid.NewGuid(); await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
            await using var staleContext = new POSContext(options);
            var stale = await staleContext.Set<CheckoutDraft>().SingleAsync(x => x.Id == id);
            await using var first = new POSContext(options);
            await using var second = new POSContext(options);
            var actor = new ActorContext(f.Actor, f.Session);
            var firstService = new AlphaService(new UnitOfWork(first), actor, new PasswordHasher<User>());
            var secondService = new AlphaService(new UnitOfWork(second), actor, new PasswordHasher<User>());
            var key = Key();
            await Task.WhenAll(firstService.CompleteDraftAsync(id, new() { ExpectedRevision = 1 }, key, default), secondService.CompleteDraftAsync(id, new() { ExpectedRevision = 1 }, key, default));
            f.Context.ChangeTracker.Clear();
            Assert.Single(await f.Context.Set<CheckoutDraft>().ToListAsync());
            stale.Currency = "USD"; stale.Revision++;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleContext.SaveChangesAsync());
            Assert.Equal(1, await f.Context.Set<AuditEvent>().CountAsync(x => x.Action == "Alpha.Sale.CompletedLocally"));
            Assert.Single(Assert.IsType<List<ActivityView>>((await f.Service.ActivityAsync(f.Actor.OrganizationId, null, default)).data));
            // Same organization and normalized name must conflict even when bypassing the application preflight.
            await using var duplicateContext = new POSContext(options);
            duplicateContext.Add(new Product { OrganizationId = f.Actor.OrganizationId, CategoryId = f.Product.CategoryId, Name = "COFFEE", Sku = "DIFFERENT" });
            await Assert.ThrowsAsync<DbUpdateException>(() => duplicateContext.SaveChangesAsync());
            // A failed write must not commit its idempotency record.
            var operationId = Guid.NewGuid();
            await using var transactionContext = new POSContext(options);
            var transaction = new UnitOfWork(transactionContext);
            await Assert.ThrowsAsync<DbUpdateException>(() => transaction.ExecuteAsync(async () =>
            {
                transaction.AlphaRepository.Add(new Register { LocationId = Guid.NewGuid(), Name = "Invalid FK" });
                transaction.OperationRepository.AddOperation(new Operation { Id = operationId, OrganizationId = f.Actor.OrganizationId, ActorId = f.Actor.Id, Key = "rollback-test" });
                await Task.CompletedTask; return true;
            }));
            Assert.False(await f.Context.Set<Operation>().AnyAsync(x => x.Id == operationId));
        }
        finally { await cleanup.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task RegisterCashierReplacementPreservesManyToManyAndRevokesRemovedAccess()
    {
        using var f = await Fixture.Create(); var manager = await f.AddActor(UserRole.Manager); var other = await f.AddActor(UserRole.Cashier);
        var service = f.For(manager.User, manager.Session);
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        await service.AssignRegisterCashiersAsync(f.Store.Id, f.Register.Id, new() { CashierIds = [f.Actor.Id, other.User.Id] }, Key(), default);
        Assert.Equal(2, await f.Context.Set<UserRegister>().CountAsync(x => x.RegisterId == f.Register.Id));
        await service.AssignRegisterCashiersAsync(f.Store.Id, f.Register.Id, new() { CashierIds = [] }, Key(), default);
        Assert.Empty(await f.Context.Set<UserRegister>().ToListAsync());
        Assert.All(await f.Context.Set<Session>().Where(x => x.UserId == f.Actor.Id || x.UserId == other.User.Id).ToListAsync(), x => Assert.True(x.Revoked));
    }

    [Fact]
    public async Task DeletingUnusedCashierRemovesAuthenticationButNeverBusinessHistory()
    {
        using var f = await Fixture.Create(); var manager = await f.AddActor(UserRole.Manager); var service = f.For(manager.User, manager.Session);
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        // The fixture cashier opened the drawer, which is business history; use a cashier with none.
        var unused = await f.AddActor(UserRole.Cashier);
        f.Context.Add(new UserRegister { UserId = unused.User.Id, RegisterId = f.Register.Id }); await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        await service.DeleteRecordAsync("user", unused.User.Id, Key(), default);
        Assert.False(await f.Context.Set<User>().AnyAsync(x => x.Id == unused.User.Id));
        Assert.False(await f.Context.Set<Session>().AnyAsync(x => x.UserId == unused.User.Id));
        Assert.False(await f.Context.Set<UserRegister>().AnyAsync(x => x.UserId == unused.User.Id));
        await AssertStatus(409, () => service.DeleteRecordAsync("user", f.Actor.Id, Key(), default));
    }

    [Fact]
    public async Task PlatformLegacyInspectionIsReadOnlyAndOmitsOperationPayloads()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        var rows = Assert.IsType<DataListResponse<object>>((await service.InspectLegacyAsync(f.Actor.OrganizationId, "categories", null, new(), default)).data);
        Assert.Single(rows.Items);
        await AssertStatus(403, () => f.Service.InspectLegacyAsync(f.Actor.OrganizationId, "categories", null, new(), default));
        await AssertStatus(400, () => service.InspectLegacyAsync(f.Actor.OrganizationId, "sessions", null, new(), default));
    }

    [Fact]
    public async Task MultipleStoreAssignmentsDoNotGrantMutationOutsideSelectedOrigin()
    {
        using var f = await Fixture.Create(); var manager = await f.AddActor(UserRole.Manager);
        var secondStore = new Location { OrganizationId = f.Actor.OrganizationId, Name = "Second", IsActive = true };
        f.Context.Add(secondStore); f.Context.Add(new UserLocation { UserId = manager.User.Id, LocationId = secondStore.Id }); await f.Context.SaveChangesAsync();
        var service = f.For(manager.User, manager.Session);
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        var product = Assert.IsType<ProductView>((await service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        await service.SelectStoreAsync(new() { StoreId = secondStore.Id }, Key(), default);
        await AssertStatus(403, () => service.DeleteProductAsync(product.Id, Key(), default));
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        await service.DeleteProductAsync(product.Id, Key(), default);
        Assert.False(await f.Context.Set<Product>().AnyAsync(x => x.Id == product.Id));
    }

    [Fact]
    public async Task PersonaCreationBoundariesAreEnforcedServerSide()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        Assert.IsType<AccountView>((await service.CreateAccountAsync(f.Actor.OrganizationId, new() { UserName = "cashier2", Password = "long-enough-password", Role = UserRole.Cashier, StoreIds = [f.Store.Id] }, Key(), default)).data);
        Assert.IsType<RegisterView>((await service.SaveRegisterAsync(f.Store.Id, null, new() { Name = "Authorized" }, Key(), default)).data);
        await AssertStatus(403, () => f.Service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default));
    }

    [Fact]
    public async Task LogoutRevokesServerSession()
    {
        using var f = await Fixture.Create();
        var settings = Microsoft.Extensions.Options.Options.Create(new JwtSettings());
        var auth = new AuthService(f.UnitOfWork, new PasswordHasher<User>(), new UnifiedPOS.API.Infrastructure.JwtService(settings), settings, new ActorContext(f.Actor, f.Session));
        await auth.LogoutAsync(default);
        Assert.True((await f.Context.Set<Session>().SingleAsync()).Revoked);
        await AssertStatus(401, () => f.Service.ContextAsync(default));
    }

    [Fact]
    public async Task ChangedCredentialCannotReuseAccountCreationKey()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        var model = new AccountInput { UserName = "newmanager", Password = "long-enough-password", Role = UserRole.Manager, StoreIds = [f.Store.Id] }; var key = Key();
        await service.CreateAccountAsync(f.Actor.OrganizationId, model, key, default);
        model.Password = "different-long-password";
        await AssertStatus(409, () => service.CreateAccountAsync(f.Actor.OrganizationId, model, key, default));
    }

    [Fact]
    public async Task SelectedStoreIdempotencyCannotReuseAnotherSessionSelection()
    {
        using var f = await Fixture.Create(); var manager = await f.AddActor(UserRole.Manager); var key = Key();
        await f.For(manager.User, manager.Session).SelectStoreAsync(new() { StoreId = f.Store.Id }, key, default);
        var otherSession = new Session { UserId = manager.User.Id, RefreshTokenHash = "SECOND-SESSION", ExpiresOn = DateTime.UtcNow.AddHours(1) };
        f.Context.Add(otherSession); await f.Context.SaveChangesAsync();
        await AssertStatus(409, () => f.For(manager.User, otherSession).SelectStoreAsync(new() { StoreId = f.Store.Id }, key, default));
        Assert.Null((await f.Context.Set<Session>().SingleAsync(x => x.Id == otherSession.Id)).SelectedStoreId);
    }

    private static async Task AssertStatus(int status, Func<Task<ResponseMessage>> action) => Assert.Equal(status, (await Assert.ThrowsAsync<PosException>(action)).StatusCode);

    private sealed class ActorContext(User user, Session session) : IRequestContext
    {
        public Guid UserId => user.Id;
        public Guid OrganizationId => user.OrganizationId;
        public Guid SessionId => session.Id;
        public Guid? RegisterId => session.RegisterId;
        public UserRole Role => user.Role;
    }

    private sealed class Fixture : IDisposable
    {
        public DbContextOptions<POSContext> Options { get; }
        public POSContext Context { get; }
        public User Actor { get; } = new() { Role = UserRole.Cashier, NormalizedUserName = "CASHIER", UserName = "cashier" };
        public Session Session { get; } = new() { RefreshTokenHash = "SESSION", ExpiresOn = DateTime.UtcNow.AddHours(1) };
        public Location Store { get; } = new() { Name = "Store", IsActive = true };
        public Register Register { get; } = new() { Name = "Register", IsActive = true };
        public Product Product { get; } = new() { Name = "Coffee", Sku = "COFFEE", Barcode = "COFFEE", PriceCents = 125, Currency = "PKR" };
        public IUnitOfWork UnitOfWork { get; }
        public AlphaService Service => For(Actor, Session);
        public AlphaService For(User user, Session session) => new(UnitOfWork, new ActorContext(user, session), new PasswordHasher<User>());
        private Fixture(DbContextOptions<POSContext>? options) { Options = options ?? new DbContextOptionsBuilder<POSContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options; Context = new(Options); UnitOfWork = Context.Database.IsRelational() ? new UnitOfWork(Context) : new TestUnitOfWork(Context); }
        public static async Task<Fixture> Create(DbContextOptions<POSContext>? options = null)
        {
            var f = new Fixture(options);
            if (f.Context.Database.IsRelational()) await f.Context.Database.MigrateAsync();
            var org = new Organization { Name = "Organization", Currency = "PKR" };
            var category = new Category { Name = "General", OrganizationId = org.Id };
            f.Actor.OrganizationId = org.Id; f.Store.OrganizationId = org.Id; f.Register.LocationId = f.Store.Id;
            f.Product.OrganizationId = org.Id; f.Product.CategoryId = category.Id; f.Product.SubmittedAtLocationId = f.Store.Id;
            f.Session.UserId = f.Actor.Id;
            f.Actor.Locations.Add(new() { UserId = f.Actor.Id, LocationId = f.Store.Id });
            f.Actor.Registers.Add(new() { UserId = f.Actor.Id, RegisterId = f.Register.Id });
            f.Context.AddRange(org, category, f.Actor, f.Store, f.Register, f.Product, f.Session);
            // Completion requires an open drawer on the register, as a cashier would have at the till.
            f.Context.Add(new CashShift { OrganizationId = org.Id, StoreId = f.Store.Id, RegisterId = f.Register.Id, Currency = org.Currency, OpenedBy = f.Actor.Id, OpenedByName = "cashier" });
            await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
            return f;
        }
        public DraftInput Input() => new() { RegisterId = Register.Id, Currency = "PKR", Lines = [new() { ProductId = Product.Id, Quantity = 2, UnitPriceCents = 125 }], PlannedCashCents = 200, PlannedCardCents = 50 };
        public ProductInput ProductInput() => new() { StoreId = Store.Id, RegisterId = Register.Id, Name = "New Product", Sku = "NEW", Barcode = "NEW", Category = "General" };
        public async Task<(User User, Session Session)> AddActor(UserRole role, bool otherOrganization = false)
        {
            Context.ChangeTracker.Clear();
            var organizationId = Actor.OrganizationId;
            if (otherOrganization)
            {
                var organization = new Organization { Name = "Other", Currency = "USD" }; Context.Add(organization); organizationId = organization.Id;
            }
            var user = new User { Role = role, OrganizationId = organizationId, NormalizedUserName = Guid.NewGuid().ToString(), UserName = role.ToString() };
            if (!otherOrganization) user.Locations.Add(new() { UserId = user.Id, LocationId = Store.Id });
            var session = new Session { UserId = user.Id, RefreshTokenHash = Guid.NewGuid().ToString(), ExpiresOn = DateTime.UtcNow.AddHours(1) };
            Context.AddRange(user, session); await Context.SaveChangesAsync(); Context.ChangeTracker.Clear(); return (user, session);
        }
        public void Dispose() => Context.Dispose();
    }

    // Real repositories and persistence hooks; InMemory cannot prove relational locking or constraints.
    private sealed class TestUnitOfWork(POSContext context) : IUnitOfWork
    {
        private readonly UnitOfWork inner = new(context);
        public IStoreImageStorage StoreImageStorage => inner.StoreImageStorage;
        public IAlphaRepository AlphaRepository => inner.AlphaRepository;
        public IOrganizationRepository OrganizationRepository => inner.OrganizationRepository;
        public IUserRepository UserRepository => inner.UserRepository;
        public ICatalogRepository CatalogRepository => inner.CatalogRepository;
        public ICustomerRepository CustomerRepository => inner.CustomerRepository;
        public IRegisterRepository RegisterRepository => inner.RegisterRepository;
        public ICheckoutRepository CheckoutRepository => inner.CheckoutRepository;
        public ISalesRepository SalesRepository => inner.SalesRepository;
        public IAuditRepository AuditRepository => inner.AuditRepository;
        public IOperationRepository OperationRepository => inner.OperationRepository;
        public IOutboxRepository OutboxRepository => inner.OutboxRepository;
        public IReportRepository ReportRepository => inner.ReportRepository;
        public ILoyaltyMemberRepository LoyaltyMemberRepository => inner.LoyaltyMemberRepository;
        public ILoyaltyPointsRepository LoyaltyPointsRepository => inner.LoyaltyPointsRepository;
        public ILoyaltyProgramRepository LoyaltyProgramRepository => inner.LoyaltyProgramRepository;
        public ILoyaltySalesRepository LoyaltySalesRepository => inner.LoyaltySalesRepository;
        public ILoyaltyAdminRepository LoyaltyAdminRepository => inner.LoyaltyAdminRepository;
        public Task SaveChangesAsync(CancellationToken ct = default) => inner.SaveChangesAsync(ct);
        public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct = default)
        {
            context.ChangeTracker.Clear();
            try { var result = await action(); await context.SaveChangesAsync(ct); return result; }
            catch { context.ChangeTracker.Clear(); throw; }
        }
    }
}

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER")))
            Skip = "Set POS_TEST_SQLSERVER to a disposable SQL Server with database create/drop privileges.";
    }
}
