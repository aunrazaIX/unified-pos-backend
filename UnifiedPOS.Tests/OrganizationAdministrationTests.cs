using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.CatalogDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task OrganizationAdminsManageTwoStoresWithoutAssignmentsOrSelection(UserRole role)
    {
        using var f = await Fixture.Create();
        await VerifyOrganizationAdministrationAsync(f, role);
    }

    [SqlServerFact]
    public async Task RelationalOrganizationAdministrationPreservesHierarchyAndReviewProjection()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
            { InitialCatalog = "UnifiedPOS_HierarchyTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        try
        {
            using var f = await Fixture.Create(options);
            await VerifyOrganizationAdministrationAsync(f, UserRole.Admin);
            Assert.NotEmpty(Assert.IsType<DataListResponse<ProductView>>((await f.Service.ProductsAsync(f.Actor.OrganizationId, null, "pending", new(), default)).data).Items);
        }
        finally
        {
            await using var cleanup = new POSContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task VerifyOrganizationAdministrationAsync(Fixture f, UserRole role)
    {
        var admin = await f.AddActor(role);
        f.Context.RemoveRange(await f.Context.Set<UserLocation>().Where(x => x.UserId == admin.User.Id).ToListAsync());
        await f.Context.SaveChangesAsync();
        var service = f.For(admin.User, admin.Session);
        var org = f.Actor.OrganizationId;
        Assert.Null(admin.Session.SelectedStoreId);
        await service.SaveOrganizationAsync(org, new() { Name = "Renamed", Currency = "PKR" }, Key(), default);
        await AssertStatus(409, () => service.SaveOrganizationAsync(org, new() { Name = "Renamed", Currency = "USD" }, Key(), default));
        await AssertStatus(403, () => service.SaveOrganizationAsync(null, new() { Name = "Forbidden" }, Key(), default));
        var second = Assert.IsType<StoreView>((await service.SaveStoreAsync(org, null, new() { Name = "Second", Address = "Road", IsActive = true }, Key(), default)).data);
        var manager = Assert.IsType<AccountView>((await service.CreateAccountAsync(org, TenantAccount(UserRole.Manager, [f.Store.Id, second.Id]), Key(), default)).data);
        await service.AssignAccountAsync(manager.Id, new() { StoreIds = [second.Id] }, Key(), default);
        foreach (var storeId in new[] { f.Store.Id, second.Id })
        {
            var register = Assert.IsType<RegisterView>((await service.SaveRegisterAsync(storeId, null, new() { Name = "New", IsActive = true }, Key(), default)).data);
            await service.SaveRegisterAsync(storeId, register.Id, new() { Name = "Renamed register", IsActive = true }, Key(), default);
            var cashier = Assert.IsType<AccountView>((await service.CreateAccountAsync(org, TenantAccount(UserRole.Cashier, [storeId], [register.Id]), Key(), default)).data);
            var session = new Session { UserId = cashier.Id, RefreshTokenHash = Guid.NewGuid().ToString(), ExpiresOn = DateTime.UtcNow.AddHours(1) };
            f.Context.Add(session); await f.Context.SaveChangesAsync();
            await service.AssignAccountAsync(cashier.Id, new() { StoreIds = [storeId], RegisterIds = [register.Id] }, Key(), default);
            Assert.True((await f.Context.Set<Session>().AsNoTracking().SingleAsync(x => x.Id == session.Id)).Revoked);
            await service.AssignRegisterCashiersAsync(storeId, register.Id, new() { CashierIds = [] }, Key(), default);
            await service.AssignRegisterCashiersAsync(storeId, register.Id, new() { CashierIds = [cashier.Id] }, Key(), default);
            var input = TenantProduct(storeId, "Product " + storeId); input.Sku = storeId.ToString(); input.Barcode = null;
            var product = Assert.IsType<ProductView>((await service.CreateProductAsync(input, Key(), default)).data);
            Assert.Equal("not-required", product.ReviewStatus);
            await service.DeleteProductAsync(product.Id, Key(), default);
            await service.DeleteRecordAsync("user", cashier.Id, Key(), default);
            await service.DeleteRecordAsync("register", register.Id, Key(), default);
        }
        await service.DeleteRecordAsync("user", manager.Id, Key(), default);
        await service.DeleteRecordAsync("store", second.Id, Key(), default);
        var audits = await f.Context.Set<AuditEvent>().Where(x => x.ActorId == admin.User.Id).ToListAsync();
        Assert.NotEmpty(audits); Assert.All(audits, x => Assert.Equal(org, x.OrganizationId));
        Assert.Contains(audits, x => x.LocationId == second.Id);
        Assert.False((await f.Context.Set<Session>().SingleAsync(x => x.Id == admin.Session.Id)).Revoked);
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task OrganizationAdminsCannotCrossTenantsOrEscalateAccounts(UserRole role)
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(role); var foreign = await f.AddActor(UserRole.Manager, true);
        var service = f.For(admin.User, admin.Session);
        var store = new Location { OrganizationId = foreign.User.OrganizationId, Name = "Foreign", IsActive = true };
        var register = new Register { LocationId = store.Id, Name = "Foreign", IsActive = true };
        var product = new Product { OrganizationId = foreign.User.OrganizationId, SubmittedAtLocationId = store.Id, CategoryId = f.Product.CategoryId, Name = "Foreign", Sku = "FOREIGN", PendingReview = true };
        f.Context.AddRange(store, register, product); await f.Context.SaveChangesAsync();
        await AssertStatus(403, () => service.SaveOrganizationAsync(foreign.User.OrganizationId, new() { Name = "No", Currency = "USD" }, Key(), default));
        await AssertStatus(403, () => service.SaveStoreAsync(foreign.User.OrganizationId, store.Id, new() { Name = "No", Address = "Road" }, Key(), default));
        await AssertStatus(403, () => service.SaveRegisterAsync(store.Id, null, new() { Name = "No" }, Key(), default));
        await AssertStatus(403, () => service.SaveRegisterAsync(store.Id, register.Id, new() { Name = "No" }, Key(), default));
        await AssertStatus(403, () => service.AssignRegisterCashiersAsync(store.Id, register.Id, new(), Key(), default));
        await AssertStatus(403, () => service.CreateAccountAsync(foreign.User.OrganizationId, TenantAccount(UserRole.Cashier, [store.Id]), Key(), default));
        await AssertStatus(403, () => service.AssignAccountAsync(foreign.User.Id, new() { StoreIds = [store.Id] }, Key(), default));
        foreach (var target in new[] { ("store", store.Id), ("register", register.Id), ("user", foreign.User.Id) })
            await AssertStatus(403, () => service.DeleteRecordAsync(target.Item1, target.Item2, Key(), default));
        await AssertStatus(403, () => service.CreateProductAsync(TenantProduct(store.Id), Key(), default));
        await AssertStatus(404, () => service.DeleteProductAsync(product.Id, Key(), default));
        await AssertStatus(403, () => service.ProductAsync(product.Id, default));
        await AssertStatus(404, () => service.ProductsAsync(f.Actor.OrganizationId, store.Id, "pending", new(), default));
        await AssertStatus(400, () => service.AssignRegisterCashiersAsync(f.Store.Id, f.Register.Id, new() { CashierIds = [foreign.User.Id] }, Key(), default));
        var review = new CatalogService(f.UnitOfWork, new ActorContext(admin.User, admin.Session));
        await AssertStatus(403, () => review.GetReviewQueueAsync(new(), default, foreign.User.OrganizationId));
        await AssertStatus(404, () => review.ReviewProductAsync(product.Id, new() { Approved = true, Reason = "No" }, Key(), default));
        foreach (var targetRole in new[] { UserRole.Owner, UserRole.Admin, UserRole.PlatformAdmin })
        {
            await AssertStatus(403, () => service.CreateAccountAsync(f.Actor.OrganizationId, TenantAccount(targetRole, []), Key(), default));
            var target = await f.AddActor(targetRole);
            await AssertStatus(403, () => service.AssignAccountAsync(target.User.Id, new(), Key(), default));
            await AssertStatus(403, () => service.DeleteRecordAsync("user", target.User.Id, Key(), default));
        }
        await AssertStatus(404, () => service.RegistersAsync(f.Actor.OrganizationId, store.Id, new(), default));
        await AssertStatus(404, () => service.SaveStoreAsync(f.Actor.OrganizationId, store.Id, new() { Name = "No", Address = "Road" }, Key(), default));
        await AssertStatus(404, () => service.SaveRegisterAsync(f.Store.Id, register.Id, new() { Name = "No" }, Key(), default));
        await AssertStatus(404, () => service.AssignRegisterCashiersAsync(f.Store.Id, register.Id, new(), Key(), default));
        await AssertStatus(400, () => service.CreateAccountAsync(f.Actor.OrganizationId, TenantAccount(UserRole.Manager, [store.Id]), Key(), default));
        await AssertStatus(400, () => service.CreateAccountAsync(f.Actor.OrganizationId, TenantAccount(UserRole.Cashier, [f.Store.Id], [register.Id]), Key(), default));
        await AssertStatus(400, () => service.AssignAccountAsync(f.Actor.Id, new() { StoreIds = [f.Store.Id, store.Id] }, Key(), default));
        await AssertStatus(400, () => service.AssignAccountAsync(f.Actor.Id, new(), Key(), default));
        var input = TenantProduct(f.Store.Id); input.RegisterId = register.Id;
        await AssertStatus(400, () => service.CreateProductAsync(input, Key(), default));
        input.RegisterId = null; input.ConfirmedSimilarIds = [product.Id];
        await AssertStatus(400, () => service.CreateProductAsync(input, Key(), default));
        await AssertStatus(403, () => service.DeleteRecordAsync("user", admin.User.Id, Key(), default));
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task OrganizationAdminReviewStatusIsPersistentAndIndependentOfSync(UserRole role)
    {
        using var f = await Fixture.Create();
        var pending = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        Assert.Equal("pending", pending.ReviewStatus);
        var admin = await f.AddActor(role); var service = f.For(admin.User, admin.Session);
        var review = new CatalogService(f.UnitOfWork, new ActorContext(admin.User, admin.Session));
        Assert.Equal(pending.Id, Assert.Single(Assert.IsType<DataListResponse<ReviewQueueItem>>((await review.GetReviewQueueAsync(new(), default)).data).Items).Id);
        await AssertStatus(400, () => review.ReviewProductAsync(pending.Id, new() { Approved = true, Reason = " " }, Key(), default));
        var key = Key(); var model = new ReviewRequest { Approved = true, Reason = "Checked" };
        await review.ReviewProductAsync(pending.Id, model, key, default);
        await review.ReviewProductAsync(pending.Id, model, key, default);
        var detail = Assert.IsType<ProductView>((await service.ProductAsync(pending.Id, default)).data);
        Assert.Equal("approved", detail.ReviewStatus); Assert.Equal("pending", detail.SyncStatus);
        Assert.Equal("approved", Assert.IsType<ProductView>((await f.Service.LookupProductAsync(f.Register.Id, "NEW", default)).data).ReviewStatus);
        var list = Assert.IsType<DataListResponse<ProductView>>((await service.ProductsAsync(f.Actor.OrganizationId, null, "pending", new(), default)).data);
        Assert.Equal("approved", list.Items.Single(x => x.Id == pending.Id).ReviewStatus);
        Assert.Equal("not-required", list.Items.Single(x => x.Id == f.Product.Id).ReviewStatus);
        Assert.Single(await f.Context.Set<AuditEvent>().Where(x => x.Action == "Product.Approved" && x.ActorId == admin.User.Id && x.OrganizationId == f.Actor.OrganizationId && x.LocationId == f.Store.Id).ToListAsync());
        var second = f.ProductInput(); second.Name = "Tea"; second.Sku = "TEA"; second.Barcode = "TEA";
        var rejected = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(second, Key(), default)).data);
        await review.ReviewProductAsync(rejected.Id, new() { Approved = false, Reason = "Incorrect" }, Key(), default);
        Assert.Equal("rejected", Assert.IsType<ProductView>((await service.ProductAsync(rejected.Id, default)).data).ReviewStatus);
        f.Context.ChangeTracker.Clear();
        var synced = await f.Context.Set<Product>().SingleAsync(x => x.Id == pending.Id); synced.SyncedOn = DateTime.UtcNow;
        await f.Context.SaveChangesAsync();
        var syncedView = Assert.IsType<ProductView>((await service.ProductAsync(pending.Id, default)).data);
        Assert.Equal("synced", syncedView.SyncStatus); Assert.Equal("approved", syncedView.ReviewStatus);
        await AssertStatus(409, () => service.DeleteProductAsync(pending.Id, Key(), default));
        (await f.Context.Set<Session>().SingleAsync(x => x.Id == admin.Session.Id)).Revoked = true; await f.Context.SaveChangesAsync();
        await AssertStatus(401, () => review.ReviewProductAsync(pending.Id, model, key, default));
        await AssertStatus(401, () => review.GetReviewQueueAsync(new(), default));
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task OrganizationAdminRetriesDependenciesAndCashierBoundariesRemainEnforced(UserRole role)
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(role); var service = f.For(admin.User, admin.Session);
        var second = Assert.IsType<StoreView>((await service.SaveStoreAsync(f.Actor.OrganizationId, null, new() { Name = "Second", Address = "Road", IsActive = true }, Key(), default)).data);
        var key = Key(); var input = new UnifiedPOS.Application.DTOs.OrganizationDTO.RegisterRequest { Name = "Replay", IsActive = true };
        await service.SaveRegisterAsync(f.Store.Id, null, input, key, default);
        await service.SaveRegisterAsync(f.Store.Id, null, input, key, default);
        Assert.Equal(1, await f.Context.Set<Register>().CountAsync(x => x.Name == "Replay"));
        await AssertStatus(409, () => service.SaveRegisterAsync(second.Id, null, input, key, default));
        input.Name = "Changed";
        await AssertStatus(409, () => service.SaveRegisterAsync(f.Store.Id, null, input, key, default));
        await f.Service.SaveDraftAsync(Guid.NewGuid(), f.Input(), Key(), default);
        await AssertStatus(409, () => service.DeleteRecordAsync("user", f.Actor.Id, Key(), default));
        await AssertStatus(409, () => service.DeleteRecordAsync("register", f.Register.Id, Key(), default));
        await AssertStatus(409, () => service.DeleteRecordAsync("store", f.Store.Id, Key(), default));
        await AssertStatus(409, () => service.DeleteProductAsync(f.Product.Id, Key(), default));
        var draft = await f.Context.Set<CheckoutDraft>().SingleAsync();
        await AssertStatus(403, () => service.QuoteDraftAsync(Guid.NewGuid(), f.Input(), Key(), default));
        await AssertStatus(403, () => service.SaveDraftAsync(Guid.NewGuid(), f.Input(), Key(), default));
        await AssertStatus(403, () => service.CompleteDraftAsync(draft.Id, new() { ExpectedRevision = draft.Revision }, Key(), default));
        f.Context.ChangeTracker.Clear();
        (await f.Context.Set<Session>().SingleAsync(x => x.Id == admin.Session.Id)).Revoked = true; await f.Context.SaveChangesAsync();
        input.Name = "Replay";
        await AssertStatus(401, () => service.SaveRegisterAsync(f.Store.Id, null, input, key, default));
    }
    [Fact]
    public async Task ManagerReviewRetriesRequireActiveSelectedAssignedStoreAndUnchangedScope()
    {
        using var f = await Fixture.Create();
        var pending = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        var manager = await f.AddActor(UserRole.Manager); var service = f.For(manager.User, manager.Session);
        var review = new CatalogService(f.UnitOfWork, new ActorContext(manager.User, manager.Session));
        var key = Key(); var input = new ReviewRequest { Approved = true, Reason = "Reviewed" };
        await AssertStatus(403, () => review.ReviewProductAsync(pending.Id, input, key, default));
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        await review.ReviewProductAsync(pending.Id, input, key, default);
        await review.ReviewProductAsync(pending.Id, input, key, default);
        f.Context.ChangeTracker.Clear();
        (await f.Context.Set<Location>().SingleAsync(x => x.Id == f.Store.Id)).IsActive = false; await f.Context.SaveChangesAsync();
        await AssertStatus(403, () => review.ReviewProductAsync(pending.Id, input, key, default));
        (await f.Context.Set<Location>().SingleAsync(x => x.Id == f.Store.Id)).IsActive = true;
        f.Context.RemoveRange(await f.Context.Set<UserLocation>().Where(x => x.UserId == manager.User.Id).ToListAsync()); await f.Context.SaveChangesAsync();
        await AssertStatus(403, () => review.ReviewProductAsync(pending.Id, input, key, default));
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task LegacyRegisterAndCashierAssignmentRoutesFollowOrganizationHierarchy(UserRole role)
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(role);
        var context = new ActorContext(admin.User, admin.Session);
        var registers = new OrganizationService(f.UnitOfWork, context);
        var input = new UnifiedPOS.Application.DTOs.OrganizationDTO.RegisterRequest { Name = "Legacy", IsActive = true };
        var key = Key();
        var register = Assert.IsType<UnifiedPOS.Application.DTOs.OrganizationDTO.RegisterResponse>((await registers.SaveRegisterAsync(f.Store.Id, null, input, key, default)).data);
        await registers.SaveRegisterAsync(f.Store.Id, register.Id, input, Key(), default);
        await registers.SaveRegisterAsync(f.Store.Id, null, input, key, default);
        Assert.Equal(1, await f.Context.Set<Register>().CountAsync(x => x.Name == "Legacy"));
        var users = new UserService(f.UnitOfWork, context, new Microsoft.AspNetCore.Identity.PasswordHasher<User>(), f.For(admin.User, admin.Session));
        await users.SetRegistersAsync(f.Actor.Id, new() { RegisterIds = [register.Id] }, Key(), default);
        Assert.True((await f.Context.Set<Session>().AsNoTracking().SingleAsync(x => x.Id == f.Session.Id)).Revoked);
        var other = await f.AddActor(UserRole.Cashier, true);
        await AssertStatus(404, () => users.SetRegistersAsync(other.User.Id, new() { RegisterIds = [register.Id] }, Key(), default));
        var foreignStore = new Location { OrganizationId = other.User.OrganizationId, Name = "Foreign", IsActive = true };
        f.Context.Add(foreignStore); await f.Context.SaveChangesAsync();
        await AssertStatus(404, () => registers.SaveRegisterAsync(foreignStore.Id, null, input, Key(), default));
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task OrganizationAdminsReviewCashierProductsAcrossTwoStores(UserRole role)
    {
        using var f = await Fixture.Create();
        var first = Assert.IsType<ProductView>((await f.Service.CreateProductAsync(f.ProductInput(), Key(), default)).data);
        var store = new Location { OrganizationId = f.Actor.OrganizationId, Name = "Second", IsActive = true };
        var register = new Register { LocationId = store.Id, Name = "Second", IsActive = true };
        var cashier = new User { OrganizationId = f.Actor.OrganizationId, Role = UserRole.Cashier, UserName = "second.cashier", NormalizedUserName = "SECOND.CASHIER" };
        cashier.Locations.Add(new() { UserId = cashier.Id, LocationId = store.Id });
        cashier.Registers.Add(new() { UserId = cashier.Id, RegisterId = register.Id });
        var session = new Session { UserId = cashier.Id, RefreshTokenHash = Guid.NewGuid().ToString(), ExpiresOn = DateTime.UtcNow.AddHours(1) };
        f.Context.AddRange(store, register, cashier, session); await f.Context.SaveChangesAsync();
        var input = TenantProduct(store.Id, "Cocoa"); input.RegisterId = register.Id;
        var second = Assert.IsType<ProductView>((await f.For(cashier, session).CreateProductAsync(input, Key(), default)).data);
        var admin = await f.AddActor(role);
        var review = new CatalogService(f.UnitOfWork, new ActorContext(admin.User, admin.Session));
        var queue = Assert.IsType<DataListResponse<ReviewQueueItem>>((await review.GetReviewQueueAsync(new(), default)).data);
        Assert.Equal(2, queue.TotalCount);
        Assert.Contains(queue.Items, x => x.Id == first.Id); Assert.Contains(queue.Items, x => x.Id == second.Id);
        await review.ReviewProductAsync(first.Id, new() { Approved = true, Reason = "Valid" }, Key(), default);
        await review.ReviewProductAsync(second.Id, new() { Approved = false, Reason = "Invalid" }, Key(), default);
        Assert.Empty(Assert.IsType<DataListResponse<ReviewQueueItem>>((await review.GetReviewQueueAsync(new(), default)).data).Items);
        var audits = await f.Context.Set<AuditEvent>().Where(x => x.ActorId == admin.User.Id).ToListAsync();
        Assert.Contains(audits, x => x.EntityId == second.Id && x.OrganizationId == f.Actor.OrganizationId && x.LocationId == store.Id && x.Action == "Product.Rejected");
        Assert.All(await f.Context.Set<Product>().Where(x => x.Id == first.Id || x.Id == second.Id).ToListAsync(), x => Assert.Null(x.SyncedOn));
    }

}
