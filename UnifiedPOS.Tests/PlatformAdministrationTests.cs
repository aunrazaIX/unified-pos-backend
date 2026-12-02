using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.API.Infrastructure;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OrganizationDTO;
using static UnifiedPOS.Application.DTOs.CatalogDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static AccountInput TenantAccount(UserRole role, Guid[] stores, Guid[]? registers = null) => new()
    {
        Name = "Tenant account", UserName = Guid.NewGuid().ToString("N"), Password = "test-only-long-password",
        Role = role, StoreIds = stores, RegisterIds = registers ?? []
    };
    private static ProductInput TenantProduct(Guid storeId, string name = "Cocoa") => new()
        { StoreId = storeId, Name = name, Sku = "COCOA", Barcode = "COCOA", Category = "Pantry" };

    [Fact]
    public async Task PlatformAdminManagesTwoTenantsWithoutChangingIdentityAndAuditsTargetTenants()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        var tenants = new List<Guid>();
        foreach (var name in new[] { "Tenant Alpha", "Tenant Beta" })
        {
            var organization = Assert.IsType<OrganizationView>((await service.SaveOrganizationAsync(null, new() { Name = name }, Key(), default)).data);
            tenants.Add(organization.Id);
            await service.SaveOrganizationAsync(organization.Id, new() { Name = name + " updated" }, Key(), default);
            var input = new LocationRequest { Name = "Central", Address = "Road", IsActive = true, GoogleMapsUrl = "https://maps.app.goo.gl/AbC123",
                TaxEnabled = true, TaxRateBasisPoints = 1800, TaxMode = TaxMode.Exclusive };
            var store = Assert.IsType<StoreView>((await service.SaveStoreAsync(organization.Id, null, input, Key(), default)).data);
            Assert.Equal(organization.Id, store.OrganizationId); Assert.True(store.TaxEnabled); Assert.Equal(1800, store.TaxRateBasisPoints);
            input.Name = "Renamed";
            await service.SaveStoreAsync(organization.Id, store.Id, input, Key(), default);
            await service.SaveStoreMapsAsync(organization.Id, store.Id, new() { GoogleMapsUrl = "https://www.google.com/maps?q=Karachi" }, Key(), default);
            var images = Assert.IsType<StoreImageView[]>((await service.UploadStoreImagesAsync(organization.Id, store.Id, [Upload()], Key(), default)).data);
            Assert.Equal("image/png", (await service.DownloadStoreImageAsync(store.Id, images[0].Id, default)).ContentType);
            await AssertStatus(409, () => service.DeleteRecordAsync("store", store.Id, Key(), default));
            await service.DeleteStoreImageAsync(organization.Id, store.Id, images[0].Id, Key(), default);
            var register = Assert.IsType<RegisterView>((await service.SaveRegisterAsync(store.Id, null, new() { Name = "Register" }, Key(), default)).data);
            await service.SaveRegisterAsync(store.Id, register.Id, new() { Name = "Renamed register" }, Key(), default);
            foreach (var role in new[] { UserRole.Owner, UserRole.Admin, UserRole.Manager, UserRole.Cashier })
            {
                var stores = role is UserRole.Manager or UserRole.Cashier ? new[] { store.Id } : [];
                var account = Assert.IsType<AccountView>((await service.CreateAccountAsync(organization.Id, TenantAccount(role, stores), Key(), default)).data);
                Assert.Equal(role, account.Role);
                if (role == UserRole.Cashier)
                {
                    await service.AssignRegisterCashiersAsync(store.Id, register.Id, new() { CashierIds = [account.Id] }, Key(), default);
                    var detail = Assert.IsType<AccountView>((await service.InspectRecordAsync("user", account.Id, default)).data);
                    Assert.Contains(register.Id, detail.RegisterIds);
                }
                await service.AssignAccountAsync(account.Id, new() { StoreIds = stores }, Key(), default);
                await service.DeleteRecordAsync("user", account.Id, Key(), default);
            }
            // Identical names/codes in two organizations are valid; uniqueness belongs to the target tenant.
            var product = Assert.IsType<ProductView>((await service.CreateProductAsync(TenantProduct(store.Id), Key(), default)).data);
            Assert.Equal(organization.Id, product.OrganizationId); Assert.Equal("pending", product.SyncStatus);
            await AssertStatus(409, () => service.CreateProductAsync(TenantProduct(store.Id), Key(), default));
            var catalog = Assert.IsType<DataListResponse<ProductView>>((await service.ProductsAsync(organization.Id, null, "pending", new(), default)).data);
            Assert.Equal(product.Id, Assert.Single(catalog.Items).Id);
            await service.DeleteProductAsync(product.Id, Key(), default);
            await service.DeleteRecordAsync("register", register.Id, Key(), default);
            await service.DeleteRecordAsync("store", store.Id, Key(), default);
            var audits = await f.Context.Set<AuditEvent>().Where(x => x.OrganizationId == organization.Id).ToListAsync();
            Assert.Contains(audits, x => x.Action == "Alpha.Store.Saved" && x.LocationId == store.Id);
            Assert.Contains(audits, x => x.Action == "Alpha.Register.Saved" && x.LocationId == store.Id);
            Assert.Contains(audits, x => x.Action == "Alpha.Product.CreatedPending" && x.LocationId == store.Id);
            Assert.Contains(audits, x => x.Action == "Alpha.Store.Image.Deleted" && x.LocationId == store.Id);
            Assert.All(audits, x => Assert.Equal(platform.User.Id, x.ActorId));
        }
        Assert.DoesNotContain(await f.Context.Set<AuditEvent>().ToListAsync(), x => x.OrganizationId == platform.User.OrganizationId);
        var actor = await f.Context.Set<User>().AsNoTracking().SingleAsync(x => x.Id == platform.User.Id);
        var session = await f.Context.Set<Session>().AsNoTracking().SingleAsync(x => x.Id == platform.Session.Id);
        Assert.Equal(platform.User.OrganizationId, actor.OrganizationId); Assert.Equal(UserRole.PlatformAdmin, actor.Role);
        Assert.Null(session.SelectedStoreId); Assert.False(session.Revoked);
    }

    [Fact]
    public async Task PlatformAdminRejectsMismatchedNestedRecordsAndCrossTenantAssignments()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        var otherStore = Assert.IsType<StoreView>((await service.SaveStoreAsync(platform.User.OrganizationId, null, new() { Name = "Other", Address = "Road", IsActive = true }, Key(), default)).data);
        var otherRegister = Assert.IsType<RegisterView>((await service.SaveRegisterAsync(otherStore.Id, null, new() { Name = "Other" }, Key(), default)).data);
        await AssertStatus(404, () => service.SaveStoreAsync(platform.User.OrganizationId, f.Store.Id, new() { Name = "Invalid", Address = "Road", IsActive = true }, Key(), default));
        await AssertStatus(404, () => service.SaveStoreMapsAsync(platform.User.OrganizationId, f.Store.Id, new(), Key(), default));
        await AssertStatus(404, () => service.UploadStoreImagesAsync(platform.User.OrganizationId, f.Store.Id, [Upload()], Key(), default));
        await AssertStatus(404, () => service.DeleteStoreImageAsync(platform.User.OrganizationId, f.Store.Id, Guid.NewGuid(), Key(), default));
        await AssertStatus(404, () => service.RegistersAsync(platform.User.OrganizationId, f.Store.Id, new(), default));
        await AssertStatus(404, () => service.SaveRegisterAsync(f.Store.Id, otherRegister.Id, new() { Name = "Invalid" }, Key(), default));
        await AssertStatus(404, () => service.AssignRegisterCashiersAsync(f.Store.Id, otherRegister.Id, new(), Key(), default));
        await AssertStatus(400, () => service.CreateAccountAsync(f.Actor.OrganizationId, TenantAccount(UserRole.Manager, [otherStore.Id]), Key(), default));
        await AssertStatus(400, () => service.CreateAccountAsync(f.Actor.OrganizationId, TenantAccount(UserRole.Cashier, [f.Store.Id], [otherRegister.Id]), Key(), default));
        await AssertStatus(400, () => service.AssignAccountAsync(f.Actor.Id, new() { StoreIds = [otherStore.Id], RegisterIds = [f.Register.Id] }, Key(), default));
        var foreignCashier = Assert.IsType<AccountView>((await service.CreateAccountAsync(platform.User.OrganizationId, TenantAccount(UserRole.Cashier, [otherStore.Id]), Key(), default)).data);
        await AssertStatus(400, () => service.AssignRegisterCashiersAsync(f.Store.Id, f.Register.Id, new() { CashierIds = [foreignCashier.Id] }, Key(), default));
        var invalidProduct = TenantProduct(f.Store.Id); invalidProduct.RegisterId = otherRegister.Id;
        await AssertStatus(400, () => service.CreateProductAsync(invalidProduct, Key(), default));
        var foreignImages = Assert.IsType<StoreImageView[]>((await service.UploadStoreImagesAsync(platform.User.OrganizationId, otherStore.Id, [Upload()], Key(), default)).data);
        await AssertStatus(404, () => service.DeleteStoreImageAsync(f.Actor.OrganizationId, f.Store.Id, foreignImages[0].Id, Key(), default));
        await AssertDownloadStatus(404, () => service.DownloadStoreImageAsync(f.Store.Id, foreignImages[0].Id, default));
        Assert.Single(await f.Context.Set<StoreImageFile>().ToListAsync());
        var foreignConfirmation = TenantProduct(otherStore.Id); foreignConfirmation.ConfirmedSimilarIds = [f.Product.Id];
        await AssertStatus(400, () => service.CreateProductAsync(foreignConfirmation, Key(), default));
        Assert.DoesNotContain(await f.Context.Set<UserLocation>().ToListAsync(), x => x.UserId == f.Actor.Id && x.LocationId == otherStore.Id);
    }

    [Fact]
    public async Task PlatformPendingReviewUsesTargetOrganizationAndNeverSynchronizesProducts()
    {
        using var f = await Fixture.Create();
        var pending = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        var review = new CatalogService(f.UnitOfWork, new ActorContext(platform.User, platform.Session));
        await AssertStatus(400, () => review.GetReviewQueueAsync(new(), default));
        var queue = Assert.IsType<DataListResponse<ReviewQueueItem>>((await review.GetReviewQueueAsync(new(), default, f.Actor.OrganizationId)).data);
        Assert.Equal(pending.Id, Assert.Single(queue.Items).Id);
        Assert.Empty(Assert.IsType<DataListResponse<ReviewQueueItem>>((await review.GetReviewQueueAsync(new(), default, platform.User.OrganizationId)).data).Items);
        var key = Key(); var input = new ReviewRequest { Approved = true, Reason = "Verified metadata" };
        await review.ReviewProductAsync(pending.Id, input, key, default);
        await review.ReviewProductAsync(pending.Id, input, key, default);
        var record = await f.Context.Set<Product>().AsNoTracking().SingleAsync(x => x.Id == pending.Id);
        Assert.False(record.PendingReview); Assert.True(record.IsActive); Assert.Null(record.SyncedOn); Assert.Equal(platform.User.Id, record.ReviewedBy);
        Assert.Empty(Assert.IsType<DataListResponse<ReviewQueueItem>>((await review.GetReviewQueueAsync(new(), default, f.Actor.OrganizationId)).data).Items);
        input.Approved = false;
        await AssertStatus(409, () => review.ReviewProductAsync(pending.Id, input, key, default));
        await AssertStatus(409, () => review.ReviewProductAsync(f.Product.Id, input, key, default));
        var audit = await f.Context.Set<AuditEvent>().SingleAsync(x => x.Action == "Product.Approved");
        Assert.Equal(f.Actor.OrganizationId, audit.OrganizationId); Assert.Equal(f.Store.Id, audit.LocationId); Assert.Equal(platform.User.Id, audit.ActorId);
        await service.DeleteProductAsync(pending.Id, Key(), default);
        f.Context.ChangeTracker.Clear();
        var synced = await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id); synced.SyncedOn = DateTime.UtcNow;
        await f.Context.SaveChangesAsync();
        await AssertStatus(409, () => service.DeleteProductAsync(synced.Id, Key(), default));
    }

    [Fact]
    public async Task PlatformReviewsRealCashierSubmissionsInTwoOrganizationsWithoutCrossTenantAccessForAdmins()
    {
        using var f = await Fixture.Create();
        var firstProduct = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        var organization = Assert.IsType<OrganizationView>((await service.SaveOrganizationAsync(null, new() { Name = "Second tenant" }, Key(), default)).data);
        var store = Assert.IsType<StoreView>((await service.SaveStoreAsync(organization.Id, null, new() { Name = "Store", Address = "Road", IsActive = true }, Key(), default)).data);
        var register = Assert.IsType<RegisterView>((await service.SaveRegisterAsync(store.Id, null, new() { Name = "Register" }, Key(), default)).data);
        var account = Assert.IsType<AccountView>((await service.CreateAccountAsync(organization.Id, TenantAccount(UserRole.Cashier, [store.Id], [register.Id]), Key(), default)).data);
        var cashier = await f.Context.Set<User>().SingleAsync(x => x.Id == account.Id);
        var session = new Session { UserId = cashier.Id, RefreshTokenHash = Guid.NewGuid().ToString(), ExpiresOn = DateTime.UtcNow.AddHours(1) };
        f.Context.Add(session); await f.Context.SaveChangesAsync();
        var input = TenantProduct(store.Id); input.RegisterId = register.Id;
        var secondProduct = Assert.IsType<ProductView>((await f.For(cashier, session).CreateProductAsync(input, Key(), default)).data);
        var review = new CatalogService(f.UnitOfWork, new ActorContext(platform.User, platform.Session));
        foreach (var target in new[] { (Organization: f.Actor.OrganizationId, Product: firstProduct.Id), (Organization: organization.Id, Product: secondProduct.Id) })
        {
            var queue = Assert.IsType<DataListResponse<ReviewQueueItem>>((await review.GetReviewQueueAsync(new(), default, target.Organization)).data);
            Assert.Equal(target.Product, Assert.Single(queue.Items).Id);
            await review.ReviewProductAsync(target.Product, new() { Approved = target.Product == firstProduct.Id, Reason = "Inspected metadata" }, Key(), default);
            var saved = await f.Context.Set<Product>().AsNoTracking().SingleAsync(x => x.Id == target.Product);
            Assert.Equal(platform.User.Id, saved.ReviewedBy); Assert.False(saved.PendingReview); Assert.Null(saved.SyncedOn);
            Assert.Equal(target.Product == firstProduct.Id, saved.IsActive);
            var audit = await f.Context.Set<AuditEvent>().SingleAsync(x => x.EntityId == target.Product && (x.Action == "Product.Approved" || x.Action == "Product.Rejected"));
            Assert.Equal(target.Organization, audit.OrganizationId); Assert.Equal(platform.User.Id, audit.ActorId);
        }
        var admin = await f.AddActor(UserRole.Admin);
        var tenantReview = new CatalogService(f.UnitOfWork, new ActorContext(admin.User, admin.Session));
        await AssertStatus(404, () => tenantReview.ReviewProductAsync(secondProduct.Id, new() { Approved = true, Reason = "Invalid cross-tenant request" }, Key(), default));
    }

    [Fact]
    public async Task PlatformReviewRejectsCorruptProductOriginAndTenantReviewKeepsItsScope()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var foreignStore = new Location { OrganizationId = platform.User.OrganizationId, Name = "Foreign", IsActive = true };
        var invalid = new Product { OrganizationId = f.Actor.OrganizationId, SubmittedAtLocationId = foreignStore.Id, CategoryId = f.Product.CategoryId, Name = "Invalid origin", Sku = "INVALID", PendingReview = true };
        f.Context.AddRange(foreignStore, invalid); await f.Context.SaveChangesAsync();
        var review = new CatalogService(f.UnitOfWork, new ActorContext(platform.User, platform.Session));
        await AssertStatus(400, () => review.ReviewProductAsync(invalid.Id, new() { Approved = true, Reason = "Review" }, Key(), default));
        await AssertStatus(404, () => f.For(platform.User, platform.Session).DeleteProductAsync(invalid.Id, Key(), default));
        var admin = await f.AddActor(UserRole.Admin);
        var tenantReview = new CatalogService(f.UnitOfWork, new ActorContext(admin.User, admin.Session));
        await AssertStatus(403, () => tenantReview.GetReviewQueueAsync(new(), default, platform.User.OrganizationId));
        var validPending = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        var manager = await f.AddActor(UserRole.Manager);
        var managerReview = new CatalogService(f.UnitOfWork, new ActorContext(manager.User, manager.Session));
        await AssertStatus(403, () => managerReview.ReviewProductAsync(validPending.Id, new() { Approved = true, Reason = "Review" }, Key(), default));
    }

    [Fact]
    public async Task PlatformRetriesBindActorTargetAndPayloadAndKeepCredentialsPrivate()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        var key = Key(); var input = new LocationRequest { Name = "Replay", Address = "Road", IsActive = true };
        var store = Assert.IsType<StoreView>((await service.SaveStoreAsync(f.Actor.OrganizationId, null, input, key, default)).data);
        await service.SaveStoreAsync(f.Actor.OrganizationId, null, input, key, default);
        Assert.Equal(1, await f.Context.Set<Location>().CountAsync(x => x.Name == "Replay"));
        await AssertStatus(409, () => service.SaveStoreAsync(platform.User.OrganizationId, null, input, key, default));
        input.Address = "Changed";
        await AssertStatus(409, () => service.SaveStoreAsync(f.Actor.OrganizationId, null, input, key, default));
        var accountInput = TenantAccount(UserRole.Admin, []); var accountKey = Key();
        var account = await service.CreateAccountAsync(f.Actor.OrganizationId, accountInput, accountKey, default);
        await service.CreateAccountAsync(f.Actor.OrganizationId, accountInput, accountKey, default);
        accountInput.Password = "a-different-test-password";
        await AssertStatus(409, () => service.CreateAccountAsync(f.Actor.OrganizationId, accountInput, accountKey, default));
        var serialized = JsonSerializer.Serialize(account);
        Assert.DoesNotContain("Password", serialized); Assert.DoesNotContain(accountInput.Password, serialized);
        var operations = await f.Context.Set<Operation>().Where(x => x.ActorId == platform.User.Id).ToListAsync();
        Assert.All(operations, x => { Assert.Equal(platform.User.OrganizationId, x.OrganizationId); Assert.DoesNotContain("test-password", x.ResponseJson); });
        var imageKey = Key();
        await service.UploadStoreImagesAsync(f.Actor.OrganizationId, store.Id, [Upload()], imageKey, default);
        await service.UploadStoreImagesAsync(f.Actor.OrganizationId, store.Id, [Upload()], imageKey, default);
        Assert.Single(await f.Context.Set<StoreImageFile>().ToListAsync());
        await AssertStatus(409, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], imageKey, default));
    }

    [Fact]
    public async Task PlatformCannotManagePlatformAccountsOrBypassDependenciesOrEnterCashierFlows()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        await AssertStatus(403, () => service.CreateAccountAsync(f.Actor.OrganizationId, TenantAccount(UserRole.PlatformAdmin, []), Key(), default));
        await AssertStatus(403, () => service.AssignAccountAsync(platform.User.Id, new(), Key(), default));
        await AssertStatus(403, () => service.DeleteRecordAsync("user", platform.User.Id, Key(), default));
        var anotherPlatform = await f.AddActor(UserRole.PlatformAdmin);
        await AssertStatus(403, () => service.AssignAccountAsync(anotherPlatform.User.Id, new(), Key(), default));
        await AssertStatus(403, () => service.DeleteRecordAsync("user", anotherPlatform.User.Id, Key(), default));
        await f.Service.SaveDraftAsync(Guid.NewGuid(), f.Input(), Key(), default);
        await AssertStatus(409, () => service.DeleteRecordAsync("user", f.Actor.Id, Key(), default));
        await AssertStatus(409, () => service.DeleteRecordAsync("store", f.Store.Id, Key(), default));
        await AssertStatus(409, () => service.DeleteRecordAsync("register", f.Register.Id, Key(), default));
        await AssertStatus(409, () => service.DeleteProductAsync(f.Product.Id, Key(), default));
        var draft = await f.Context.Set<CheckoutDraft>().SingleAsync();
        await AssertStatus(403, () => service.SaveDraftAsync(Guid.NewGuid(), f.Input(), Key(), default));
        await AssertStatus(403, () => service.QuoteDraftAsync(Guid.NewGuid(), f.Input(), Key(), default));
        await AssertStatus(403, () => service.CompleteDraftAsync(draft.Id, new() { ExpectedRevision = draft.Revision }, Key(), default));
        await AssertStatus(403, () => service.DeleteDraftAsync(draft.Id, new() { ExpectedRevision = draft.Revision }, Key(), default));
        await AssertStatus(403, () => service.LookupProductAsync(f.Register.Id, "COFFEE", default));
        await AssertStatus(403, () => service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default));
        var legacy = new CatalogService(f.UnitOfWork, new ActorContext(platform.User, platform.Session));
        await AssertStatus(403, () => legacy.SaveProductAsync(f.Product.Id, new(), Key(), default));
        await AssertStatus(403, () => legacy.AdjustStockAsync(f.Store.Id, f.Product.Id, new(), Key(), default));
        await AssertStatus(403, () => legacy.MergeAsync(new(), Key(), default));
        Assert.Empty(await f.Context.Set<Sale>().ToListAsync()); Assert.Empty(await f.Context.Set<Payment>().ToListAsync());
    }

    [Fact]
    public async Task PlatformAssignmentRevokesTargetSessionsWithoutRevokingItsOwnIdentity()
    {
        using var f = await Fixture.Create(); var manager = await f.AddActor(UserRole.Manager);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        await service.AssignAccountAsync(manager.User.Id, new() { StoreIds = [f.Store.Id] }, Key(), default);
        f.Context.ChangeTracker.Clear();
        Assert.True((await f.Context.Set<Session>().SingleAsync(x => x.Id == manager.Session.Id)).Revoked);
        Assert.False((await f.Context.Set<Session>().SingleAsync(x => x.Id == platform.Session.Id)).Revoked);
        await service.AssignRegisterCashiersAsync(f.Store.Id, f.Register.Id, new() { CashierIds = [f.Actor.Id] }, Key(), default);
        f.Context.ChangeTracker.Clear();
        // Unchanged membership does not revoke a session; removing it does.
        Assert.False((await f.Context.Set<Session>().SingleAsync(x => x.Id == f.Session.Id)).Revoked);
        await service.AssignRegisterCashiersAsync(f.Store.Id, f.Register.Id, new() { CashierIds = [] }, Key(), default);
        f.Context.ChangeTracker.Clear();
        Assert.True((await f.Context.Set<Session>().SingleAsync(x => x.Id == f.Session.Id)).Revoked);
        Assert.False((await f.Context.Set<Session>().SingleAsync(x => x.Id == platform.Session.Id)).Revoked);
    }

    [Fact]
    public async Task PlatformMutationAndReviewRetriesStillRequireLiveSession()
    {
        using var f = await Fixture.Create();
        var pending = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        var review = new CatalogService(f.UnitOfWork, new ActorContext(platform.User, platform.Session));
        var key = Key(); var model = new ReviewRequest { Approved = true, Reason = "Reviewed" };
        await review.ReviewProductAsync(pending.Id, model, key, default);
        f.Context.ChangeTracker.Clear();
        (await f.Context.Set<Session>().SingleAsync(x => x.Id == platform.Session.Id)).Revoked = true;
        await f.Context.SaveChangesAsync();
        await AssertStatus(401, () => review.ReviewProductAsync(pending.Id, model, key, default));
        await AssertStatus(401, () => service.SaveRegisterAsync(f.Store.Id, null, new() { Name = "Denied" }, Key(), default));
    }

    [Theory]
    [InlineData("GET", "/api/v1/catalog/review-queue", true)]
    [InlineData("POST", "/api/v1/catalog/products/11111111-1111-1111-1111-111111111111/review", true)]
    [InlineData("DELETE", "/api/v1/catalog/products/11111111-1111-1111-1111-111111111111/review", false)]
    [InlineData("POST", "/api/v1/catalog/products", false)]
    [InlineData("PUT", "/api/v1/catalog/products/11111111-1111-1111-1111-111111111111", false)]
    [InlineData("POST", "/api/v1/catalog/products/merge", false)]
    [InlineData("POST", "/api/v1/catalog/locations/11111111-1111-1111-1111-111111111111/products/22222222-2222-2222-2222-222222222222/stock-adjustments", false)]
    [InlineData("POST", "/api/v1/sales/11111111-1111-1111-1111-111111111111/payments", false)]
    [InlineData("POST", "/api/v1/carts", false)]
    [InlineData("POST", "/api/v1/catalog/products/not-an-id/review", false)]
    public async Task PlatformMiddlewareAllowsOnlyExplicitLegacyCatalogReviewRoutes(string method, string path, bool allowed)
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var http = new DefaultHttpContext(); http.Request.Method = method; http.Request.Path = path; http.Response.Body = new MemoryStream();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(JwtClaims.UserId, platform.User.Id.ToString()), new Claim(JwtClaims.OrganizationId, platform.User.OrganizationId.ToString()),
            new Claim(JwtClaims.SessionId, platform.Session.Id.ToString()), new Claim(JwtClaims.Role, UserRole.PlatformAdmin.ToString())
        }, "test"));
        var reached = false;
        var middleware = new SessionValidationMiddleware(_ => { reached = true; return Task.CompletedTask; });
        await middleware.InvokeAsync(http, f.UnitOfWork);
        Assert.Equal(allowed, reached); Assert.Equal(allowed ? 200 : 403, http.Response.StatusCode);
    }
}
