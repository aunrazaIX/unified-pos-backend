using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static ProductUpdateInput Update(long revision, long? priceCents = 300, string name = "Coffee", string currency = "PKR") =>
        new() { ExpectedRevision = revision, Name = name, Category = "General", Description = "", PriceCents = priceCents, Currency = currency, IsActive = true };

    private static StoreProductPriceInput StorePriceInput(long revision, long? priceCents) => new() { ExpectedRevision = revision, PriceCents = priceCents, Currency = "PKR" };

    private static async Task<AlphaService> SelectedManagerAsync(Fixture f)
    {
        var manager = await f.AddActor(UserRole.Manager);
        var service = f.For(manager.User, manager.Session);
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        return service;
    }

    private static async Task MutateProductAsync(Fixture f, Action<Product> change)
    {
        change(await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id));
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    public async Task OrganizationAdminEditsProductWithRevisionControl(UserRole role)
    {
        using var f = await Fixture.Create();
        var admin = await f.AddActor(role);
        var service = f.For(admin.User, admin.Session);

        var view = Assert.IsType<ProductView>((await service.UpdateProductAsync(f.Product.Id, Update(1, 300, "Coffee Beans"), Key(), default)).data);
        Assert.Equal(("Coffee Beans", 300L, "PKR", 2L), (view.Name, view.PriceCents, view.Currency, view.Revision));
        Assert.Equal("COFFEE", view.Sku);

        await AssertStatus(409, () => service.UpdateProductAsync(f.Product.Id, Update(1), Key(), default));
        await AssertStatus(400, () => service.UpdateProductAsync(f.Product.Id, Update(2, currency: "USD"), Key(), default));
        Assert.Equal(3.00m, (await f.Context.Set<Product>().AsNoTracking().SingleAsync(x => x.Id == f.Product.Id)).Price);
        Assert.True(await f.Context.Set<AuditEvent>().AnyAsync(x => x.Action == "Alpha.Product.UpdatedWithPrice" && x.EntityId == f.Product.Id));
    }

    [Fact]
    public async Task SyncedProductsKeepThriveMetadataButAllowPriceChanges()
    {
        using var f = await Fixture.Create();
        await MutateProductAsync(f, x => x.SyncedOn = DateTime.UtcNow);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);

        await AssertStatus(409, () => service.UpdateProductAsync(f.Product.Id, Update(2, name: "Renamed"), Key(), default));
        var view = Assert.IsType<ProductView>((await service.UpdateProductAsync(f.Product.Id, Update(2, 450), Key(), default)).data);
        Assert.Equal((450L, "synced"), (view.PriceCents, view.SyncStatus));

        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => manager.UpdateProductAsync(f.Product.Id, Update(3, 500), Key(), default));
    }

    [Fact]
    public async Task ManagerEditsOnlyOwnOriginPendingProductsAndCashierCannotEdit()
    {
        using var f = await Fixture.Create();
        var manager = await SelectedManagerAsync(f);
        Assert.Equal(200L, Assert.IsType<ProductView>((await manager.UpdateProductAsync(f.Product.Id, Update(1, 200), Key(), default)).data).PriceCents);

        var otherStore = new Location { OrganizationId = f.Actor.OrganizationId, Name = "Other", IsActive = true };
        var foreign = new Product { OrganizationId = f.Actor.OrganizationId, CategoryId = f.Product.CategoryId, Name = "Tea", Sku = "TEA", SubmittedAtLocationId = otherStore.Id };
        f.Context.AddRange(otherStore, foreign); await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        await AssertStatus(403, () => manager.UpdateProductAsync(foreign.Id, Update(1, 100, "Tea"), Key(), default));
        await AssertStatus(403, () => f.Service.UpdateProductAsync(f.Product.Id, Update(2), Key(), default));

        var outsider = await f.AddActor(UserRole.Admin, otherOrganization: true);
        await AssertStatus(403, () => f.For(outsider.User, outsider.Session).UpdateProductAsync(f.Product.Id, Update(2), Key(), default));
    }

    [Fact]
    public async Task QuoteAndDraftChargeServerPriceAndFlagReasonedOverrides()
    {
        using var f = await Fixture.Create();
        var input = f.Input();
        input.Lines[0].UnitPriceCents = null;
        var quote = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(Guid.NewGuid(), input, Key(), default)).data);
        var line = Assert.Single(quote.Lines!);
        Assert.Equal((125L, AlphaService.CatalogPriceSource, 250L), (line.UnitPriceCents, line.PriceSource, line.LineTotalCents));

        var overridden = f.Input();
        overridden.Lines[0].UnitPriceCents = 100; overridden.PlannedCashCents = 200; overridden.PlannedCardCents = 0;
        await AssertStatus(400, () => f.Service.SaveDraftAsync(Guid.NewGuid(), overridden, Key(), default));
        overridden.Lines[0].PriceOverrideReason = "  Damaged packaging  ";
        var draft = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(Guid.NewGuid(), overridden, Key(), default)).data);
        var saved = Assert.Single(draft.Lines);
        Assert.Equal((100L, 125L, AlphaService.OverridePriceSource, "Damaged packaging"), (saved.UnitPriceCents, saved.ServerPriceCents, saved.PriceSource, saved.PriceOverrideReason));
        Assert.Equal(AlphaService.OverrideCalculationBasis, draft.CalculationBasis);
        Assert.Equal(200, draft.TotalCents);
    }

    [Fact]
    public async Task UnpricedProductsRequireAnExplicitReasonedPrice()
    {
        using var f = await Fixture.Create();
        await MutateProductAsync(f, x => x.PriceCents = null);
        var input = f.Input();
        input.Lines[0].UnitPriceCents = null;
        await AssertStatus(400, () => f.Service.SaveDraftAsync(Guid.NewGuid(), input, Key(), default));
        input.Lines[0].UnitPriceCents = 125; input.Lines[0].PriceOverrideReason = "Shelf label";
        Assert.Equal(AlphaService.OverridePriceSource, Assert.Single(Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(Guid.NewGuid(), input, Key(), default)).data).Lines).PriceSource);
    }

    [Fact]
    public async Task StorePriceOverridesCatalogPriceAndIsRevisionControlled()
    {
        using var f = await Fixture.Create();
        var manager = await SelectedManagerAsync(f);
        var initial = Assert.IsType<StoreProductPriceView>((await f.Service.StoreProductPriceAsync(f.Store.Id, f.Product.Id, default)).data);
        Assert.Equal((125L, (long?)null, 125L, 0L), (initial.CatalogPriceCents, initial.StorePriceCents, initial.EffectivePriceCents, initial.Revision));

        await AssertStatus(403, () => f.Service.SaveStoreProductPriceAsync(f.Store.Id, f.Product.Id, StorePriceInput(0, 150), Key(), default));
        var set = Assert.IsType<StoreProductPriceView>((await manager.SaveStoreProductPriceAsync(f.Store.Id, f.Product.Id, StorePriceInput(0, 150), Key(), default)).data);
        Assert.Equal((150L, 1L), (set.EffectivePriceCents, set.Revision));
        await AssertStatus(409, () => manager.SaveStoreProductPriceAsync(f.Store.Id, f.Product.Id, StorePriceInput(0, 160), Key(), default));

        var input = f.Input();
        input.Lines[0].UnitPriceCents = null; input.PlannedCashCents = 300; input.PlannedCardCents = 0;
        var draft = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(Guid.NewGuid(), input, Key(), default)).data);
        Assert.Equal((300L, AlphaService.CatalogPriceSource), (draft.TotalCents, Assert.Single(draft.Lines).PriceSource));
        var lookup = Assert.IsType<ProductView>((await f.Service.LookupProductAsync(f.Register.Id, "COFFEE", default)).data);
        Assert.Equal((125L, (long?)150), (lookup.PriceCents, lookup.StorePriceCents));

        var cleared = Assert.IsType<StoreProductPriceView>((await manager.SaveStoreProductPriceAsync(f.Store.Id, f.Product.Id, StorePriceInput(1, null), Key(), default)).data);
        Assert.Equal((125L, 2L), (cleared.EffectivePriceCents, cleared.Revision));
    }

    [Fact]
    public async Task CatalogPriceChangeInvalidatesOutstandingQuotes()
    {
        using var f = await Fixture.Create(); await SetTax(f, true, 125, TaxMode.Exclusive);
        var id = Guid.NewGuid(); var input = f.Input();
        input.Lines[0].UnitPriceCents = null; input.PlannedCashCents = 253; input.PlannedCardCents = 0;
        input.QuoteId = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(id, input, Key(), default)).data).QuoteId;
        var admin = await f.AddActor(UserRole.Admin);
        await f.For(admin.User, admin.Session).UpdateProductAsync(f.Product.Id, Update(1, 130), Key(), default);
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
    }

    [Fact]
    public async Task LegacyDecimalPriceEditsStayInSyncAndAdvanceRevision()
    {
        using var f = await Fixture.Create();
        var product = await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id);
        product.Price = 9.99m;
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var stored = await f.Context.Set<Product>().AsNoTracking().SingleAsync(x => x.Id == f.Product.Id);
        Assert.Equal((999L, "PKR", 2L), (stored.PriceCents, stored.Currency, stored.Revision));
    }
}
