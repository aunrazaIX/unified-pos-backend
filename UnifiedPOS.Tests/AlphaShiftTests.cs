using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static async Task<ShiftView> CurrentShiftAsync(Fixture f) =>
        Assert.IsType<ShiftView>((await f.Service.CurrentShiftAsync(f.Register.Id, default)).data);

    private static async Task<ShiftView> CloseFixtureShiftAsync(Fixture f, long counted = 0)
    {
        var shift = await CurrentShiftAsync(f);
        return Assert.IsType<ShiftView>((await f.Service.CloseShiftAsync(shift.Id, new() { ExpectedRevision = shift.Revision, CountedCashCents = counted }, Key(), default)).data);
    }

    private static async Task<DraftView> CompleteCashSaleAsync(Fixture f, long received = 250)
    {
        var id = await SavedDraftAsync(f);
        return Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(id, Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 250, CashReceivedCents = received }), Key(), default)).data);
    }

    [Fact]
    public async Task OnlyOneOpenShiftPerRegisterAndOnlyCashiersOpen()
    {
        using var f = await Fixture.Create();
        await AssertStatus(409, () => f.Service.OpenShiftAsync(f.Register.Id, new() { OpeningFloatCents = 100 }, Key(), default));
        await CloseFixtureShiftAsync(f);
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => manager.OpenShiftAsync(f.Register.Id, new() { OpeningFloatCents = 100 }, Key(), default));
        var opened = Assert.IsType<ShiftView>((await f.Service.OpenShiftAsync(f.Register.Id, new() { OpeningFloatCents = 100 }, Key(), default)).data);
        Assert.Equal(("open", 100L, "PKR"), (opened.Status, opened.ExpectedCashCents, opened.Currency));
        await CloseFixtureShiftAsync(f);
        Assert.Null((await f.Service.CurrentShiftAsync(f.Register.Id, default)).data);
    }

    [Fact]
    public async Task ExpectedCashCombinesFloatCashSalesAndMovementsAndCloseSnapshotsVariance()
    {
        using var f = await Fixture.Create();
        await CloseFixtureShiftAsync(f);
        var shift = Assert.IsType<ShiftView>((await f.Service.OpenShiftAsync(f.Register.Id, new() { OpeningFloatCents = 1000 }, Key(), default)).data);
        var sale = await CompleteCashSaleAsync(f, received: 300);
        Assert.Equal(shift.Id, sale.ShiftId);

        shift = Assert.IsType<ShiftView>((await f.Service.AddCashMovementAsync(shift.Id, new() { ExpectedRevision = 1, Type = AlphaService.PayInMovement, AmountCents = 100, Reason = "Float top-up" }, Key(), default)).data);
        await AssertStatus(409, () => f.Service.AddCashMovementAsync(shift.Id, new() { ExpectedRevision = 1, Type = AlphaService.DropMovement, AmountCents = 1, Reason = "Stale" }, Key(), default));
        await AssertStatus(409, () => f.Service.AddCashMovementAsync(shift.Id, new() { ExpectedRevision = 2, Type = AlphaService.PayOutMovement, AmountCents = 1351, Reason = "Too much" }, Key(), default));
        shift = Assert.IsType<ShiftView>((await f.Service.AddCashMovementAsync(shift.Id, new() { ExpectedRevision = 2, Type = AlphaService.DropMovement, AmountCents = 200, Reason = "Safe drop" }, Key(), default)).data);
        Assert.Equal((1, 250L, 1150L), (shift.SalesCount, shift.CashSalesCents, shift.ExpectedCashCents));

        var closed = Assert.IsType<ShiftView>((await f.Service.CloseShiftAsync(shift.Id, new() { ExpectedRevision = shift.Revision, CountedCashCents = 1140, Note = "Short" }, Key(), default)).data);
        Assert.Equal(("closed", 1150L, 1140L, -10L), (closed.Status, closed.ExpectedCashCents, closed.CountedCashCents, closed.VarianceCents));
        await AssertStatus(409, () => f.Service.AddCashMovementAsync(shift.Id, new() { ExpectedRevision = closed.Revision, Type = AlphaService.PayInMovement, AmountCents = 1, Reason = "Late" }, Key(), default));
        var draft = await SavedDraftAsync(f);
        await AssertStatus(409, () => f.Service.CompleteDraftAsync(draft, new() { ExpectedRevision = 1 }, Key(), default));

        var movements = Assert.IsType<DataListResponse<CashMovementView>>((await f.Service.CashMovementsAsync(shift.Id, new(), default)).data);
        Assert.Equal([AlphaService.DropMovement, AlphaService.PayInMovement], movements.Items.Select(x => x.Type));
    }

    [Fact]
    public async Task DrawerRolesAndImmutability()
    {
        using var f = await Fixture.Create();
        var shift = await CurrentShiftAsync(f);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var platformService = f.For(platform.User, platform.Session);
        await AssertStatus(403, () => platformService.CloseShiftAsync(shift.Id, new() { ExpectedRevision = 1 }, Key(), default));
        await AssertStatus(403, () => platformService.OpenShiftAsync(f.Register.Id, new(), Key(), default));
        Assert.IsType<ShiftView>((await platformService.ShiftAsync(shift.Id, default)).data);

        var owner = await f.AddActor(UserRole.Owner);
        var ownerService = f.For(owner.User, owner.Session);
        await AssertStatus(403, () => ownerService.AddCashMovementAsync(shift.Id, new() { ExpectedRevision = 1, Type = AlphaService.PayInMovement, AmountCents = 1, Reason = "x" }, Key(), default));
        var manager = await SelectedManagerAsync(f);
        shift = Assert.IsType<ShiftView>((await manager.AddCashMovementAsync(shift.Id, new() { ExpectedRevision = 1, Type = AlphaService.PayInMovement, AmountCents = 5, Reason = "Change" }, Key(), default)).data);
        Assert.Equal("closed", Assert.IsType<ShiftView>((await ownerService.CloseShiftAsync(shift.Id, new() { ExpectedRevision = shift.Revision, CountedCashCents = 5 }, Key(), default)).data).Status);

        f.Context.ChangeTracker.Clear();
        var row = await f.Context.Set<CashShift>().SingleAsync(x => x.Id == shift.Id);
        row.CountedCashCents = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
        f.Context.ChangeTracker.Clear();
        f.Context.Remove(await f.Context.Set<CashMovement>().FirstAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task DayCloseRequiresClosedShiftsTotalsPerCurrencyAndBlocksFurtherSales()
    {
        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f);
        var manager = await SelectedManagerAsync(f);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await AssertStatus(409, () => manager.CreateDayCloseAsync(f.Store.Id, new() { BusinessDate = today }, Key(), default));
        await AssertStatus(400, () => manager.CreateDayCloseAsync(f.Store.Id, new() { BusinessDate = today.AddDays(1) }, Key(), default));
        await AssertStatus(403, () => f.Service.CreateDayCloseAsync(f.Store.Id, new() { BusinessDate = today }, Key(), default));
        await CloseFixtureShiftAsync(f, counted: 250);

        var close = Assert.IsType<DayCloseView>((await manager.CreateDayCloseAsync(f.Store.Id, new() { BusinessDate = today, Note = "Z1" }, Key(), default)).data);
        var total = Assert.Single(close.Totals);
        Assert.Equal(("PKR", 1, 250L, 250L, 0L), (total.Currency, total.SalesCount, total.TotalCents, total.CashCents, total.CardCents));
        Assert.Equal((1, 0L), (close.ShiftCount, close.ShiftVarianceCents));
        await AssertStatus(409, () => manager.CreateDayCloseAsync(f.Store.Id, new() { BusinessDate = today }, Key(), default));

        await f.Service.OpenShiftAsync(f.Register.Id, new(), Key(), default);
        var draft = await SavedDraftAsync(f);
        await AssertStatus(409, () => f.Service.CompleteDraftAsync(draft, new() { ExpectedRevision = 1 }, Key(), default));
        Assert.Single(Assert.IsType<DataListResponse<DayCloseView>>((await manager.DayClosesAsync(f.Store.Id, new(), default)).data).Items);
    }

    [Fact]
    public async Task ReceiptsAreSequentialPerStoreAndHonorSettings()
    {
        using var f = await Fixture.Create();
        var first = await CompleteCashSaleAsync(f, received: 300);
        var second = await CompleteCashSaleAsync(f);
        Assert.Equal((1L, 2L), (first.ReceiptNumber!.Value, second.ReceiptNumber!.Value));

        var receipt = Assert.IsType<ReceiptView>((await f.Service.ReceiptAsync(first.Id, default)).data);
        Assert.Equal((1L, 250L, 50L, AlphaService.RecordedExternallyPaymentStatus, AlphaService.ReceiptNotice), (receipt.ReceiptNumber!.Value, receipt.TotalCents, receipt.ChangeDueCents, receipt.PaymentStatus, receipt.Notice));
        Assert.Equal(250L, Assert.Single(receipt.Lines).LineTotalCents);
        Assert.NotNull(receipt.TaxAmountCents);

        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => f.Service.SaveReceiptSettingsAsync(f.Store.Id, new() { Header = "x" }, Key(), default));
        var settings = Assert.IsType<ReceiptSettingsView>((await manager.SaveReceiptSettingsAsync(f.Store.Id, new() { ExpectedRevision = 0, Header = " Welcome ", Footer = "Thanks", ShowTaxBreakdown = false }, Key(), default)).data);
        Assert.Equal(("Welcome", 1L), (settings.Header, settings.Revision));
        await AssertStatus(409, () => manager.SaveReceiptSettingsAsync(f.Store.Id, new() { ExpectedRevision = 0 }, Key(), default));
        receipt = Assert.IsType<ReceiptView>((await f.Service.ReceiptAsync(first.Id, default)).data);
        Assert.Equal(("Welcome", "Thanks", (long?)null), (receipt.Store.Header, receipt.Store.Footer, receipt.TaxAmountCents));

        var draft = await SavedDraftAsync(f);
        await AssertStatus(409, () => f.Service.ReceiptAsync(draft, default));
    }
}
