using System.Text;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Fact]
    public async Task PlatformReportsPageGloballyAndPreserveCurrencyAndScope()
    {
        using var f = await Fixture.Create();
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        var otherStore = new Location { OrganizationId = platform.User.OrganizationId, Name = "Other store", IsActive = true };
        var otherRegister = new Register { LocationId = otherStore.Id, Name = "Other register" };
        var otherSale = new CheckoutDraft { OrganizationId = platform.User.OrganizationId, StoreId = otherStore.Id,
            RegisterId = otherRegister.Id, CashierId = platform.User.Id, Currency = "USD", CashierName = "Other cashier",
            RegisterName = otherRegister.Name, CompletedOn = DateTime.UtcNow, TotalCents = 700, SubtotalCents = 700, LineCount = 1 };
        var firstSale = new CheckoutDraft { OrganizationId = f.Actor.OrganizationId, StoreId = f.Store.Id,
            RegisterId = f.Register.Id, CashierId = f.Actor.Id, Currency = "PKR", CashierName = "cashier",
            RegisterName = f.Register.Name, CompletedOn = DateTime.UtcNow.AddMinutes(-1), TotalCents = 250, SubtotalCents = 250, LineCount = 1 };
        f.Context.AddRange(otherStore, otherRegister, otherSale, firstSale);
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var page = Assert.IsType<DataListResponse<DraftView>>((await service.PlatformDraftsAsync(new(), true,
            new Pagination { PageSize = 1 }, default)).data);
        Assert.Equal(2, page.TotalCount);
        Assert.Single(page.Items);
        var second = Assert.IsType<DataListResponse<DraftView>>((await service.PlatformDraftsAsync(new(), true,
            new Pagination { CurrentPage = 2, PageSize = 1 }, default)).data);
        Assert.NotEqual(page.Items[0].Id, Assert.Single(second.Items).Id);
        var scoped = Assert.IsType<DataListResponse<DraftView>>((await service.PlatformDraftsAsync(
            new() { OrganizationId = platform.User.OrganizationId }, true, new(), default)).data);
        Assert.Equal(otherSale.Id, Assert.Single(scoped.Items).Id);
        var from = DateTime.UtcNow.AddHours(-1); var to = DateTime.UtcNow.AddHours(1);
        var report = Assert.IsType<PlatformSalesReportView>((await service.PlatformSalesReportAsync(
            new() { From = from, To = to }, new(), default)).data);
        Assert.Equal(2, report.Rows.TotalCount);
        Assert.Equal(2, report.Totals.Length);
        Assert.Contains(report.Rows.Items, x => x.OrganizationId == f.Actor.OrganizationId && x.StoreId == f.Store.Id && x.Report.Currency == "PKR" && x.Report.NetSalesCents == 250);
        Assert.Contains(report.Rows.Items, x => x.OrganizationId == platform.User.OrganizationId && x.StoreId == otherStore.Id && x.Report.Currency == "USD" && x.Report.NetSalesCents == 700);
        await AssertStatus(400, () => service.PlatformDraftsAsync(new() { OrganizationId = f.Actor.OrganizationId, StoreId = otherStore.Id }, true, new(), default));
        await AssertStatus(403, () => f.Service.PlatformDraftsAsync(new(), true, new(), default));
    }

    private static ReportQuery Today(string groupBy = "day") => new() { From = DateTime.UtcNow.Date, To = DateTime.UtcNow.Date.AddDays(1), GroupBy = groupBy };

    [Fact]
    public async Task StockDirectoryReportsStatusesAndAdjustmentsAreAuditedAndBounded()
    {
        using var f = await Fixture.Create();
        var manager = await SelectedManagerAsync(f);
        var untracked = Assert.Single(Assert.IsType<DataListResponse<StockView>>((await f.Service.StockAsync(f.Store.Id, new(), new(), default)).data).Items);
        Assert.Equal((StockRules.Untracked, 0m), (untracked.Status, untracked.OnHand));

        await AssertStatus(403, () => f.Service.AdjustStockAsync(f.Store.Id, new() { ProductId = f.Product.Id, QuantityDelta = 5, Reason = "received" }, Key(), default));
        await AssertStatus(409, () => manager.AdjustStockAsync(f.Store.Id, new() { ProductId = f.Product.Id, QuantityDelta = -1, Reason = "damaged" }, Key(), default));
        await AssertStatus(400, () => manager.AdjustStockAsync(f.Store.Id, new() { ProductId = f.Product.Id, QuantityDelta = 0, Reason = "count" }, Key(), default));
        var received = Assert.IsType<StockView>((await manager.AdjustStockAsync(f.Store.Id, new() { ProductId = f.Product.Id, QuantityDelta = 5, Reason = "received", Note = "PO-1" }, Key(), default)).data);
        Assert.Equal((5m, StockRules.InStock), (received.OnHand, received.Status));
        var reorder = Assert.IsType<StockView>((await manager.SetReorderLevelAsync(f.Store.Id, f.Product.Id, new() { ReorderLevel = 4 }, Key(), default)).data);
        Assert.Equal(StockRules.InStock, reorder.Status);

        await CompleteCashSaleAsync(f);
        Assert.Empty(Assert.IsType<DataListResponse<StockView>>((await f.Service.StockAsync(f.Store.Id, new() { LowStockOnly = true }, new(), default)).data).Items);
        var stock = Assert.Single(Assert.IsType<DataListResponse<StockView>>((await f.Service.StockAsync(f.Store.Id, new(), new(), default)).data).Items);
        Assert.Equal((5m, StockRules.InStock), (stock.OnHand, stock.Status));
        var movements = Assert.IsType<DataListResponse<StockMovementView>>((await manager.StockMovementsAsync(f.Store.Id, new() { ProductId = f.Product.Id }, new(), default)).data);
        Assert.Equal(["received"], movements.Items.Select(x => x.Reason));
        await AssertStatus(403, () => f.Service.StockMovementsAsync(f.Store.Id, new(), new(), default));
        Assert.True(await f.Context.Set<AuditEvent>().AnyAsync(x => x.Action == "Alpha.Stock.Adjusted" && x.Reason == "received"));
    }

    [Fact]
    public async Task SalesLeaveLocalStockUntracked()
    {
        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f);
        var admin = await f.AddActor(UserRole.Admin);
        var summary = Assert.IsType<CatalogSummaryView>((await f.For(admin.User, admin.Session).CatalogSummaryAsync(f.Actor.OrganizationId, null, default)).data);
        Assert.Equal((1, 1, 0, 0, 0, 0), (summary.TotalProducts, summary.PendingProducts, summary.SyncedProducts, summary.UnpricedProducts, summary.LowStockProducts, summary.OutOfStockProducts));
        Assert.Equal(StockRules.Untracked, Assert.Single(Assert.IsType<DataListResponse<StockView>>((await f.Service.StockAsync(f.Store.Id, new(), new(), default)).data).Items).Status);
    }

    [Fact]
    public async Task HeartbeatMarksRegisterOnlineAndDevicesAreDescriptiveOnly()
    {
        using var f = await Fixture.Create();
        var beat = Assert.IsType<HeartbeatView>((await f.Service.HeartbeatAsync(f.Register.Id, default)).data);
        Assert.True(beat.Online);
        var second = Assert.IsType<HeartbeatView>((await f.Service.HeartbeatAsync(f.Register.Id, default)).data);
        Assert.Equal(beat.LastSeenAt, second.LastSeenAt);

        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => manager.HeartbeatAsync(f.Register.Id, default));
        await AssertStatus(403, () => f.Service.SaveRegisterDevicesAsync(f.Store.Id, f.Register.Id, new(), Key(), default));
        var register = Assert.IsType<RegisterView>((await manager.SaveRegisterDevicesAsync(f.Store.Id, f.Register.Id, new() { ReceiptPrinter = " Epson TM-T20 ", Scanner = "Zebra", CardTerminalLabel = "Counter 1" }, Key(), default)).data);
        Assert.Equal(("Epson TM-T20", "Counter 1", true), (register.ReceiptPrinter, register.CardTerminalLabel, register.Online));

        var listed = Assert.Single(Assert.IsType<DataListResponse<RegisterView>>((await manager.RegistersAsync(f.Actor.OrganizationId, f.Store.Id, new(), default)).data).Items);
        Assert.True(listed.Online);
        var summary = Assert.IsType<StoreSummaryView>((await f.Service.StoreSummaryAsync(f.Store.Id, default)).data);
        Assert.Equal((1, 1, 1), (summary.Registers, summary.RegistersOnline, summary.OpenShifts));
    }

    [Fact]
    public async Task SalesReportGroupsPerCurrencyAndScopesByPersona()
    {
        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f, received: 300);
        await CompleteCashSaleAsync(f);
        var owner = await f.AddActor(UserRole.Owner);
        var service = f.For(owner.User, owner.Session);

        var byDay = Assert.IsType<SalesReportView>((await service.SalesReportAsync(f.Actor.OrganizationId, Today(), default)).data);
        var row = Assert.Single(byDay.Rows);
        Assert.Equal((DateTime.UtcNow.ToString("yyyy-MM-dd"), "PKR", 2, 500L, 500L, 250L), (row.Key, row.Currency, row.TransactionCount, row.TotalCents, row.CashCents, row.AverageBasketCents));
        Assert.Equal(500L, Assert.Single(byDay.Totals).TotalCents);

        var byStore = Assert.Single(Assert.IsType<SalesReportView>((await service.SalesReportAsync(f.Actor.OrganizationId, Today("store"), default)).data).Rows);
        Assert.Equal("Store", byStore.Label);
        var byCategory = Assert.Single(Assert.IsType<SalesReportView>((await service.SalesReportAsync(f.Actor.OrganizationId, Today("category"), default)).data).Rows);
        Assert.Equal(("General", 2, 500L), (byCategory.Label, byCategory.TransactionCount, byCategory.TotalCents));
        var top = Assert.Single(Assert.IsType<TopProductsView>((await service.TopProductsAsync(f.Actor.OrganizationId, Today(), default)).data).Rows);
        Assert.Equal((4L, 500L), (top.Quantity, top.AmountCents));

        await AssertStatus(403, () => f.Service.SalesReportAsync(f.Actor.OrganizationId, Today(), default));
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => manager.SalesReportAsync(f.Actor.OrganizationId, new() { From = DateTime.UtcNow.Date, To = DateTime.UtcNow.Date.AddDays(1), StoreId = Guid.NewGuid() }, default));
        Assert.Single(Assert.IsType<SalesReportView>((await manager.SalesReportAsync(f.Actor.OrganizationId, Today(), default)).data).Rows);
        await AssertStatus(400, () => service.SalesReportAsync(f.Actor.OrganizationId, new() { From = DateTime.UtcNow, To = DateTime.UtcNow.AddDays(-1) }, default));
        await AssertStatus(400, () => service.SalesReportAsync(f.Actor.OrganizationId, new() { From = DateTime.UtcNow.AddDays(-400), To = DateTime.UtcNow }, default));
        var outsider = await f.AddActor(UserRole.Admin, otherOrganization: true);
        await AssertStatus(403, () => f.For(outsider.User, outsider.Session).SalesReportAsync(f.Actor.OrganizationId, Today(), default));
    }

    [Fact]
    public async Task CsvExportNeutralizesFormulaCells()
    {
        var csv = Encoding.UTF8.GetString(CsvExport.Build(["name", "amount"], [["=HYPERLINK(\"x\")", -5L], ["Tea, green", 3L]]));
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\",-5", csv);
        Assert.Contains("\"Tea, green\",3", csv);

        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f);
        var owner = await f.AddActor(UserRole.Owner);
        var file = await f.For(owner.User, owner.Session).ExportSalesReportAsync(f.Actor.OrganizationId, Today("cashier"), default);
        Assert.StartsWith("sales-cashier-", file.FileName);
        Assert.Contains("transactionCount", Encoding.UTF8.GetString(file.Content));
    }

    [Fact]
    public async Task PlatformSummaryIsPlatformOnlyAndCoordinatesAreValidated()
    {
        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var platformService = f.For(platform.User, platform.Session);
        var summary = Assert.Single(Assert.IsType<DataListResponse<PlatformOrganizationSummary>>((await platformService.PlatformSummaryAsync(new(), default)).data).Items);
        Assert.Equal((1, 1, 250L), (summary.Stores, summary.Registers, Assert.Single(summary.TodaySales).TotalCents));
        await AssertStatus(403, () => f.Service.PlatformSummaryAsync(new(), default));

        await AssertStatus(400, () => platformService.SaveStoreMapsAsync(f.Actor.OrganizationId, f.Store.Id, new() { Latitude = 24.8607m }, Key(), default));
        var store = Assert.IsType<StoreView>((await platformService.SaveStoreMapsAsync(f.Actor.OrganizationId, f.Store.Id, new() { Latitude = 24.86071234m, Longitude = 67.0011m }, Key(), default)).data);
        Assert.Equal((24.860712m, 67.0011m), (store.Latitude!.Value, store.Longitude!.Value));
    }
}
