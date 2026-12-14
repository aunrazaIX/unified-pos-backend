using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.DiscountDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static async Task<DiscountView> ActiveDiscountAsync(Fixture f, ConfigurationInput config, bool activate = true)
    {
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        var org = f.Actor.OrganizationId;
        var saved = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, config, 0, Key(), default));
        var configured = DiscountData<DiscountView>(await service.DiscountLifecycleAsync(org, saved.Id, new() { ExpectedRevision = 1, State = "configured" }, Key(), default));
        return activate ? DiscountData<DiscountView>(await service.DiscountLifecycleAsync(org, saved.Id, new() { ExpectedRevision = 2, State = DiscountEngine.ActiveState }, Key(), default)) : configured;
    }

    private static async Task<(Guid Id, QuoteView Quote)> QuotedSaveAsync(Fixture f, DraftInput input, AlphaService? service = null)
    {
        var id = Guid.NewGuid();
        service ??= f.Service;
        var quote = Assert.IsType<QuoteView>((await service.QuoteDraftAsync(id, input, Key(), default)).data);
        input.QuoteId = quote.QuoteId;
        input.PlannedCashCents = quote.TotalCents; input.PlannedCardCents = 0;
        await service.SaveDraftAsync(id, input, Key(), default);
        return (id, quote);
    }

    private static ConfigurationInput Automatic(Benefit benefit) => new() { Name = "Auto", Benefit = benefit, Application = new() { Method = "automatic" } };

    [Fact]
    public async Task ActiveAutomaticDiscountReducesTotalsAndIsFrozenOnReceipt()
    {
        using var f = await Fixture.Create();
        var discount = await ActiveDiscountAsync(f, Automatic(new Percentage { BasisPoints = 1000 }));
        Assert.True(discount.Readiness.Executable);

        var unquoted = f.Input(); unquoted.PlannedCashCents = 225; unquoted.PlannedCardCents = 0;
        await AssertStatus(409, () => f.Service.SaveDraftAsync(Guid.NewGuid(), unquoted, Key(), default));

        var (id, quote) = await QuotedSaveAsync(f, f.Input());
        Assert.Equal((25L, 225L), (quote.DiscountCents, quote.TotalCents));
        var completed = Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(id, Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 225, CashReceivedCents = 225 }), Key(), default)).data);
        var applied = Assert.Single(completed.Discounts!);
        Assert.Equal((discount.Id, AlphaService.AutomaticDiscountSource, 25L), (applied.DiscountId!.Value, applied.Source, applied.AmountCents));
        var receipt = Assert.IsType<ReceiptView>((await f.Service.ReceiptAsync(id, default)).data);
        Assert.Equal((25L, 225L), (receipt.DiscountCents, receipt.TotalCents));
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, f.Input(), Key(), default));
    }

    [Fact]
    public async Task ConfiguredDiscountsNeverExecuteAndUnsupportedOnesCannotActivate()
    {
        using var f = await Fixture.Create();
        await ActiveDiscountAsync(f, Automatic(new Percentage { BasisPoints = 1000 }), activate: false);
        var quote = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(Guid.NewGuid(), f.Input(), Key(), default)).data);
        Assert.Equal((0L, 250L), (quote.DiscountCents, quote.TotalCents));
        Assert.Equal(409, (await Assert.ThrowsAsync<PosException>(() => ActiveDiscountAsync(f, Automatic(new BuyGet { BuyQuantity = 2, RewardQuantity = 1 })))).StatusCode);
    }

    [Fact]
    public async Task CouponAppliesOnlyWhenMatchedAndPausingBeforeCompletionRequiresRequote()
    {
        using var f = await Fixture.Create();
        var discount = await ActiveDiscountAsync(f, new() { Name = "Coupon", Benefit = new FixedCart { AmountMinor = 100 }, Application = new() { Method = "coupon", Coupon = "SAVE" } });
        var wrong = f.Input(); wrong.CouponCode = "NOPE";
        await AssertStatus(400, () => f.Service.QuoteDraftAsync(Guid.NewGuid(), wrong, Key(), default));
        var plain = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(Guid.NewGuid(), f.Input(), Key(), default)).data);
        Assert.Equal(0, plain.DiscountCents);

        var input = f.Input(); input.CouponCode = " save ";
        var (id, quote) = await QuotedSaveAsync(f, input);
        Assert.Equal((100L, 150L), (quote.DiscountCents, quote.TotalCents));
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        await f.For(platform.User, platform.Session).DiscountLifecycleAsync(f.Actor.OrganizationId, discount.Id, new() { ExpectedRevision = 3, State = "paused" }, Key(), default);
        await AssertStatus(409, () => f.Service.CompleteDraftAsync(id, Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 150, CashReceivedCents = 150 }), Key(), default));
    }

    [Fact]
    public async Task ManualDiscountNeedsReasonAndManagerApprovalAboveCashierLimit()
    {
        using var f = await Fixture.Create();
        var input = f.Input(); input.ManualDiscount = new() { AmountCents = 50, Reason = "Damaged box" };
        await AssertStatus(403, () => f.Service.QuoteDraftAsync(Guid.NewGuid(), input, Key(), default));
        input.ManualDiscount = new() { AmountCents = 50, BasisPoints = 100, Reason = "Damaged box" };
        await AssertStatus(400, () => f.Service.QuoteDraftAsync(Guid.NewGuid(), input, Key(), default));

        var id = Guid.NewGuid();
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => f.Service.ApproveDiscountAsync(id, new() { RegisterId = f.Register.Id, MaxBasisPoints = 1000, Reason = "Damaged" }, Key(), default));
        var approval = Assert.IsType<DiscountApprovalView>((await manager.ApproveDiscountAsync(id, new() { RegisterId = f.Register.Id, MaxBasisPoints = 1000, Reason = "Damaged" }, Key(), default)).data);
        input.ManualDiscount = new() { AmountCents = 50, Reason = "Damaged box", ApprovalId = approval.ApprovalId };
        await AssertStatus(403, () => f.Service.QuoteDraftAsync(id, input, Key(), default));
        input.ManualDiscount.AmountCents = 25;
        var quote = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(id, input, Key(), default)).data);
        input.QuoteId = quote.QuoteId; input.PlannedCashCents = 225; input.PlannedCardCents = 0;
        await f.Service.SaveDraftAsync(id, input, Key(), default);
        var completed = Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(id, Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 225, CashReceivedCents = 225 }), Key(), default)).data);
        Assert.Equal(("Damaged box", AlphaService.CashierDiscountSource), (Assert.Single(completed.Discounts!).Reason, completed.Discounts![0].Source));
        Assert.NotNull((await f.Context.Set<DiscountApproval>().SingleAsync()).UsedOn);
    }

    [Fact]
    public async Task OwnerLimitLetsCashierDiscountWithoutApprovalAndPlatformCannotChangeIt()
    {
        using var f = await Fixture.Create();
        var org = f.Actor.OrganizationId;
        var owner = await f.AddActor(UserRole.Owner);
        var ownerService = f.For(owner.User, owner.Session);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        await AssertStatus(403, () => f.For(platform.User, platform.Session).SaveDiscountSettingsAsync(org, new() { CashierManualDiscountLimitBasisPoints = 500 }, Key(), default));
        await AssertStatus(409, () => ownerService.SaveDiscountSettingsAsync(org, new() { CashierManualDiscountLimitBasisPoints = 500, ExpectedRevision = 3 }, Key(), default));
        var settings = Assert.IsType<DiscountSettingsView>((await ownerService.SaveDiscountSettingsAsync(org, new() { CashierManualDiscountLimitBasisPoints = 500 }, Key(), default)).data);
        Assert.Equal(1, settings.Revision);

        var input = f.Input(); input.ManualDiscount = new() { BasisPoints = 400, Reason = "Loyal customer" };
        var quote = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(Guid.NewGuid(), input, Key(), default)).data);
        Assert.Equal((10L, 240L), (quote.DiscountCents, quote.TotalCents));
    }

    [Fact]
    public void EngineHonoursTargetsCapsMinimumsAndAvailabilityWindows()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var category = Guid.NewGuid(); var store = Guid.NewGuid();
        DiscountEngine.CartLine[] cart = [new(a, category, 3, 400), new(b, Guid.NewGuid(), 1, 1000)];
        var config = Automatic(new FixedItem { AmountMinor = 100 });
        config.Qualifying = new() { Mode = "categories", CategoryIds = [category] };
        config.Usage.ApplicationsPerSale = 2;
        Assert.Equal(200, DiscountEngine.Saving(config, cart, new HashSet<Guid>()));
        Assert.Equal(0, DiscountEngine.Saving(config, cart, new HashSet<Guid> { a }));
        config.Conditions.MaximumSavingMinor = 150;
        Assert.Equal(150, DiscountEngine.Saving(config, cart, new HashSet<Guid>()));
        config.Conditions.MinimumSpendMinor = 2000;
        Assert.Equal(0, DiscountEngine.Saving(config, cart, new HashSet<Guid>()));
        config.Conditions.ExcludedItemsCountForMinimum = true;
        Assert.Equal(150, DiscountEngine.Saving(config, cart, new HashSet<Guid>()));
        Assert.Equal(0, DiscountEngine.Saving(Automatic(new Threshold { ThresholdMinor = 5000, BasisPoints = 1000 }), cart, new HashSet<Guid>()));
        Assert.Equal(1400, DiscountEngine.Saving(Automatic(new SpecialPrice { PriceMinor = 200 }), cart, new HashSet<Guid>()));

        var monday = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var windowed = Automatic(new Percentage { BasisPoints = 100 });
        windowed.Availability = new() { StoreIds = [store], Weekdays = [1], DailyStart = new(9, 0), DailyEnd = new(11, 0) };
        Assert.True(DiscountEngine.IsAvailable(windowed, store, monday));
        Assert.False(DiscountEngine.IsAvailable(windowed, Guid.NewGuid(), monday));
        Assert.False(DiscountEngine.IsAvailable(windowed, store, monday.AddHours(2)));
        Assert.False(DiscountEngine.IsAvailable(windowed, store, monday.AddDays(1)));
        windowed.Availability.Channel = "ecommerce";
        Assert.False(DiscountEngine.IsAvailable(windowed, store, monday));
    }
}
