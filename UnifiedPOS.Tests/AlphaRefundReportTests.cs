using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static async Task<SalesReportRow> TotalRowAsync(AlphaService service, Fixture f, string groupBy = "day") =>
        Assert.Single(Assert.IsType<SalesReportView>((await service.SalesReportAsync(f.Actor.OrganizationId, Today(groupBy), default)).data).Totals);

    private static async Task<long> ExpectedDrawerCashAsync(Fixture f) =>
        Assert.IsType<ShiftView>((await f.Service.CurrentShiftAsync(f.Register.Id, default)).data).ExpectedCashCents;

    [Fact]
    public async Task ReceiptLookupReturnsRefundableLinesWithinAssignedStore()
    {
        using var f = await Fixture.Create();
        var sale = await CompleteCashSaleAsync(f);
        var result = Assert.IsType<SaleRefundsView>((await f.Service.RefundableReceiptAsync(f.Store.Id, sale.ReceiptNumber!.Value, default)).data);
        Assert.Equal(sale.Id, result.SaleId);
        Assert.Equal(2, Assert.Single(result.Lines).RefundableQuantity);
        await AssertStatus(400, () => f.Service.RefundableReceiptAsync(f.Store.Id, 0, default));
        await AssertStatus(404, () => f.Service.RefundableReceiptAsync(f.Store.Id, long.MaxValue, default));
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        await AssertStatus(403, () => f.For(platform.User, platform.Session).RefundableReceiptAsync(f.Store.Id, sale.ReceiptNumber.Value, default));
    }

    [Fact]
    public async Task CashierCanRefundReceiptDirectlyAndRetrySafely()
    {
        using var f = await Fixture.Create();
        var sale = await CompleteCashSaleAsync(f);
        var lineId = (await f.Context.Set<CheckoutDraftLine>().SingleAsync()).Id;
        var input = new RefundInput { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Damaged", Method = AlphaService.CashTender };
        var key = Key();
        var refund = Assert.IsType<RefundView>((await f.Service.RefundReceiptSaleAsync(f.Store.Id, sale.ReceiptNumber!.Value, input, key, default)).data);
        await f.Service.RefundReceiptSaleAsync(f.Store.Id, sale.ReceiptNumber.Value, input, key, default);
        Assert.Equal(125, refund.AmountCents);
        Assert.Single(await f.Context.Set<AlphaRefund>().ToListAsync());
        await AssertStatus(409, () => f.Service.RefundReceiptSaleAsync(f.Store.Id, sale.ReceiptNumber.Value, input, Key(), default));
    }

    [Fact]
    public async Task PartialRefundsDoNotAffectStockOrDrawerAndReduceNetSales()
    {
        using var f = await Fixture.Create();
        var sale = await CompleteCashSaleAsync(f);
        Assert.Single(sale.Lines);
        var lineId = (await f.Context.Set<CheckoutDraftLine>().SingleAsync()).Id;
        var manager = await SelectedManagerAsync(f);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var refundOne = new RefundInput { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Damaged", Method = AlphaService.CashTender };
        await AssertStatus(403, () => f.Service.RefundSaleAsync(sale.Id, refundOne, Key(), default));
        await AssertStatus(403, () => f.For(platform.User, platform.Session).RefundSaleAsync(sale.Id, refundOne, Key(), default));
        var drawerBefore = await ExpectedDrawerCashAsync(f);

        var first = Assert.IsType<RefundView>((await manager.RefundSaleAsync(sale.Id, refundOne, Key(), default)).data);
        Assert.Equal((AlphaService.RefundKind, 125L), (first.Kind, first.AmountCents));
        Assert.Null(first.ShiftId);
        Assert.Equal(drawerBefore, await ExpectedDrawerCashAsync(f));
        Assert.False(await f.Context.Set<StoreStock>().AnyAsync());
        await AssertStatus(409, () => manager.RefundSaleAsync(sale.Id, refundOne, Key(), default));
        await AssertStatus(409, () => manager.VoidSaleAsync(sale.Id, new() { ExpectedRevision = 1, Reason = "Mistake" }, Key(), default));
        await AssertStatus(400, () => manager.RefundSaleAsync(sale.Id, new() { ExpectedRevision = 1, Lines = [new() { LineId = lineId, Quantity = 2 }], Reason = "Too many" }, Key(), default));

        var second = Assert.IsType<RefundView>((await manager.RefundSaleAsync(sale.Id, new() { ExpectedRevision = 1, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Damaged", Method = AlphaService.ExternalCardTender }, Key(), default)).data);
        Assert.Equal(125, second.AmountCents);
        var state = Assert.IsType<SaleRefundsView>((await manager.SaleRefundsAsync(sale.Id, default)).data);
        Assert.Equal((250L, 0L, 2L, 0), (state.RefundedCents, state.RefundableCents, state.Revision, state.Lines[0].RefundableQuantity));
        var receipt = Assert.IsType<RefundReceiptView>((await manager.RefundReceiptAsync(second.Id, default)).data);
        Assert.Equal((sale.ReceiptNumber, "card-external"), (receipt.SaleReceiptNumber, receipt.Method));
        Assert.True(receipt.ReceiptNumber > sale.ReceiptNumber!.Value);

        var total = await TotalRowAsync(manager, f);
        Assert.Equal((250L, 250L, 2, 0, 0L), (total.TotalCents, total.RefundCents, total.RefundCount, total.VoidCount, total.NetSalesCents));
        Assert.False(await f.Context.Set<StockMovement>().AnyAsync(x => x.Reason == AlphaService.RefundStockReason));
    }

    [Fact]
    public async Task CashRefundSucceedsWithoutAnOpenShift()
    {
        using var f = await Fixture.Create();
        var sale = await CompleteCashSaleAsync(f);
        var lineId = (await f.Context.Set<CheckoutDraftLine>().SingleAsync()).Id;
        var shift = await f.Context.Set<CashShift>().SingleAsync();
        shift.ClosedOn = DateTime.UtcNow;
        await f.Context.SaveChangesAsync();
        var manager = await SelectedManagerAsync(f);

        var refund = Assert.IsType<RefundView>((await manager.RefundSaleAsync(sale.Id, new()
        {
            ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Damaged", Method = AlphaService.CashTender
        }, Key(), default)).data);

        Assert.Null(refund.ShiftId);
        Assert.Equal(125, refund.AmountCents);
    }

    [Fact]
    public async Task VoidReversesWholeSaleAndCostDrivesMarginCoverage()
    {
        using var f = await Fixture.Create();
        var owner = await f.AddActor(UserRole.Owner);
        var ownerService = f.For(owner.User, owner.Session);
        var manager = await SelectedManagerAsync(f);
        var update = new ProductUpdateInput { ExpectedRevision = 1, Name = "Coffee", Category = "General", PriceCents = 125, Currency = "PKR", CostCents = 100 };
        await AssertStatus(403, () => manager.UpdateProductAsync(f.Product.Id, update, Key(), default));
        var costed = Assert.IsType<ProductView>((await ownerService.UpdateProductAsync(f.Product.Id, update, Key(), default)).data);
        Assert.Equal(100, costed.CostCents);
        Assert.Null(Assert.IsType<ProductView>((await f.Service.ProductAsync(f.Product.Id, default)).data).CostCents);
        Assert.Equal(100, Assert.IsType<ProductView>((await ownerService.UpdateProductAsync(f.Product.Id, new() { ExpectedRevision = 2, Name = "Coffee", Category = "General", PriceCents = 125, Currency = "PKR" }, Key(), default)).data).CostCents);

        var sale = await CompleteCashSaleAsync(f);
        var row = await TotalRowAsync(ownerService, f);
        Assert.Equal((200L, 50L, 10_000), (row.CostCents!.Value, row.GrossMarginCents!.Value, row.CostCoverageBasisPoints!.Value));
        Assert.NotNull(row.AverageCheckoutSeconds);
        Assert.Equal((0L, 0), (row.DiscountCents!.Value, row.DiscountedSalesCount!.Value));

        var voided = Assert.IsType<RefundView>((await manager.VoidSaleAsync(sale.Id, new() { ExpectedRevision = 0, Reason = "Rang up wrong customer" }, Key(), default)).data);
        Assert.Equal((AlphaService.VoidKind, 250L), (voided.Kind, voided.AmountCents));
        Assert.False(await f.Context.Set<StoreStock>().AnyAsync());
        await AssertStatus(409, () => manager.VoidSaleAsync(sale.Id, new() { ExpectedRevision = 1, Reason = "Again" }, Key(), default));

        await ownerService.UpdateProductAsync(f.Product.Id, new() { ExpectedRevision = 3, Name = "Coffee", Category = "General", PriceCents = 125, Currency = "PKR", ClearCost = true }, Key(), default);
        await CompleteCashSaleAsync(f);
        row = await TotalRowAsync(ownerService, f);
        Assert.Equal((1, 500L, 250L), (row.VoidCount, row.TotalCents, row.NetSalesCents));
        Assert.Null(row.CostCents); Assert.Null(row.GrossMarginCents);
        Assert.Equal(5_000, row.CostCoverageBasisPoints);
    }

    [Fact]
    public async Task ReportsCarryDiscountsAndUseTheStoreZoneWhenPinned()
    {
        using var f = await Fixture.Create();
        // The fixture's entities are detached after seeding; update the stored row.
        (await f.Context.Set<Location>().SingleAsync(x => x.Id == f.Store.Id)).TimeZoneId = "Asia/Karachi";
        await f.Context.SaveChangesAsync();
        f.Context.ChangeTracker.Clear();
        await ActiveDiscountAsync(f, Automatic(new UnifiedPOS.Application.DTOs.DiscountDTO.Percentage { BasisPoints = 1000 }));
        var (id, _) = await QuotedSaveAsync(f, f.Input());
        await f.Service.CompleteDraftAsync(id, Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 225, CashReceivedCents = 225 }), Key(), default);
        var manager = await SelectedManagerAsync(f);
        var report = Assert.IsType<SalesReportView>((await manager.SalesReportAsync(f.Actor.OrganizationId, new() { From = DateTime.UtcNow.AddHours(-2), To = DateTime.UtcNow.AddHours(1), GroupBy = "hour" }, default)).data);
        Assert.Equal("Asia/Karachi", report.TimeZoneId);
        var row = Assert.Single(report.Rows);
        Assert.Equal(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi")).ToString("yyyy-MM-dd'T'HH':00'"), row.Key);
        Assert.Equal((25L, 1), (row.DiscountCents!.Value, row.DiscountedSalesCount!.Value));
        var owner = await f.AddActor(UserRole.Owner);
        Assert.Equal("UTC", Assert.IsType<SalesReportView>((await f.For(owner.User, owner.Session).SalesReportAsync(f.Actor.OrganizationId, Today(), default)).data).TimeZoneId);
        await AssertStatus(400, () => manager.SalesReportAsync(f.Actor.OrganizationId, new() { From = DateTime.UtcNow.AddDays(-400), To = DateTime.UtcNow, GroupBy = "day" }, default));
        Assert.Empty(Assert.IsType<SalesReportView>((await manager.SalesReportAsync(f.Actor.OrganizationId, new() { From = DateTime.UtcNow.AddDays(-30), To = DateTime.UtcNow.AddDays(-29), GroupBy = "store" }, default)).data).Rows);
    }
}
