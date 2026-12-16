using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.InsightsDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static DashboardQuery LastDay() => new() { From = DateTime.UtcNow.AddDays(-1), To = DateTime.UtcNow.AddHours(1) };

    private static async Task<AlphaService> OwnerAsync(Fixture f)
    {
        var owner = await f.AddActor(UserRole.Owner);
        return f.For(owner.User, owner.Session);
    }

    [Fact]
    public async Task PlatformActivityScopesAndNetsSales()
    {
        using var f = await Fixture.Create();
        await AssertStatus(403, () => f.Service.ActivityDashboardAsync(new(), default));
        await CompleteCashSaleAsync(f);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        var result = Assert.IsType<ActivityDashboardView>((await service.ActivityDashboardAsync(new() { Period = "today" }, default)).data);
        var pkr = Assert.Single(result.Currencies, x => x.Currency == "PKR");
        Assert.Equal(250, pkr.NetSalesCents.Current);
        Assert.Equal(1, pkr.Transactions.Current);
        Assert.Equal(250, pkr.AverageBasketCents.Current);
        Assert.Null(pkr.FinanceCents);
        Assert.Null(pkr.LoyaltyPoints);
        Assert.Equal(250, pkr.Series.Sum(x => x.CurrentCents));
        Assert.Equal(0, Assert.Single(Assert.IsType<ActivityDashboardView>((await service.ActivityDashboardAsync(new() { Currency = "USD" }, default)).data).Currencies).NetSalesCents.Current);
        await AssertStatus(404, () => service.ActivityDashboardAsync(new() { OrganizationId = f.Actor.OrganizationId, StoreId = Guid.NewGuid() }, default));
    }

    [Fact]
    public async Task DashboardReportsEnforceRolesRangesAndEmptyResults()
    {
        using var f = await Fixture.Create();
        var org = f.Actor.OrganizationId;
        var owner = await OwnerAsync(f);
        var manager = await SelectedManagerAsync(f);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var platformService = f.For(platform.User, platform.Session);

        await AssertStatus(403, () => f.Service.DiscountReportAsync(org, LastDay(), default));
        await AssertStatus(403, () => f.Service.CustomerReportAsync(org, LastDay(), default));
        await AssertStatus(403, () => f.Service.OverviewAsync(org, new() { Period = "today" }, default));
        await AssertStatus(403, () => f.Service.TargetsAsync(org, new(), default));
        await AssertStatus(403, () => f.Service.TargetProgressAsync(org, new(), default));
        await AssertStatus(403, () => f.Service.ExceptionsAsync(org, new(), default));
        await AssertStatus(403, () => f.Service.StoreHealthAsync(f.Store.Id, default));
        await AssertStatus(403, () => manager.DiscountReportAsync(org, new() { From = DateTime.UtcNow.AddDays(-1), To = DateTime.UtcNow, StoreId = Guid.NewGuid() }, default));
        await AssertStatus(400, () => owner.DiscountReportAsync(org, new() { From = DateTime.UtcNow.AddDays(-400), To = DateTime.UtcNow }, default));
        await AssertStatus(400, () => owner.CustomerReportAsync(org, new() { From = DateTime.UtcNow, To = DateTime.UtcNow.AddDays(-1) }, default));

        var empty = Assert.IsType<DiscountReportView>((await platformService.DiscountReportAsync(org, LastDay(), default)).data);
        Assert.Empty(empty.Rows); Assert.Empty(empty.Totals); Assert.Equal(0, empty.ManualApprovals);
        var customers = Assert.IsType<CustomerReportView>((await manager.CustomerReportAsync(org, LastDay(), default)).data);
        Assert.Equal((0, 0, 0, 0, f.Store.Id), (customers.IdentifiedSalesCount, customers.AnonymousSalesCount, customers.NewCustomers, customers.ReturningCustomers, customers.StoreId!.Value));
        var overview = Assert.IsType<OverviewView>((await platformService.OverviewAsync(org, new() { Period = "month" }, default)).data);
        Assert.Equal((0L, 0L, (int?)null), (overview.NetSalesCents.Current, overview.Transactions.Current, overview.NetSalesCents.ChangeBasisPoints));
        Assert.Equal(24, overview.Hourly.Length); Assert.Empty(overview.Categories); Assert.Empty(overview.StoreRanking);
        Assert.Equal(DateTime.DaysInMonth(DateTime.UtcNow.Year, DateTime.UtcNow.Month), overview.Series.Length);
        await AssertStatus(403, () => platformService.SaveTargetAsync(org, new() { Period = "month", PeriodStart = new DateOnly(2026, 1, 1), Currency = "PKR", TargetCents = 1 }, Key(), default));
    }

    [Fact]
    public async Task OverviewNetsRefundsAndKeepsCurrenciesApart()
    {
        using var f = await Fixture.Create();
        var org = f.Actor.OrganizationId;
        var sale = await CompleteCashSaleAsync(f);
        var manager = await SelectedManagerAsync(f);
        var lineId = (await f.Context.Set<CheckoutDraftLine>().SingleAsync()).Id;
        await manager.RefundSaleAsync(sale.Id, new() { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Damaged", Method = AlphaService.CashTender }, Key(), default);
        var owner = await OwnerAsync(f);

        var overview = Assert.IsType<OverviewView>((await owner.OverviewAsync(org, new() { Period = "today" }, default)).data);
        Assert.Equal(("PKR", "UTC"), (overview.Currency, overview.TimeZoneId));
        Assert.Equal((125L, 1L, 250L), (overview.NetSalesCents.Current, overview.Transactions.Current, overview.AverageBasketCents.Current));
        Assert.Equal(overview.From.AddDays(-7), overview.PreviousFrom);
        Assert.Equal(125L, overview.Hourly.Sum());
        Assert.Equal(125L, overview.Series.Sum(x => x.CurrentCents));
        var category = Assert.Single(overview.Categories);
        Assert.Equal((250L, 10_000), (category.AmountCents, category.ShareBasisPoints));
        var store = Assert.Single(overview.StoreRanking);
        Assert.Equal((f.Store.Id, 125L, 1, (int?)null), (store.StoreId, store.NetSalesCents, store.Transactions, store.GrowthBasisPoints));

        var usd = Assert.IsType<OverviewView>((await owner.OverviewAsync(org, new() { Period = "today", Currency = "USD" }, default)).data);
        Assert.Equal((0L, 0L), (usd.NetSalesCents.Current, usd.Transactions.Current));
        Assert.Empty(usd.Categories); Assert.Empty(usd.StoreRanking);
        Assert.Empty(Assert.IsType<OverviewView>((await manager.OverviewAsync(org, new() { Period = "week" }, default)).data).StoreRanking);

        var customers = Assert.IsType<CustomerReportView>((await owner.CustomerReportAsync(org, LastDay(), default)).data);
        Assert.Equal((0, 1), (customers.IdentifiedSalesCount, customers.AnonymousSalesCount));

        var exceptions = Assert.IsType<ExceptionItem[]>((await manager.ExceptionsAsync(org, new(), default)).data);
        var refund = Assert.Single(exceptions, x => x.Kind == "refund");
        Assert.Equal((125L, "PKR", sale.Id), (refund.AmountCents!.Value, refund.Currency, refund.EntityId));
        Assert.DoesNotContain(exceptions, x => x.Kind == "stock-adjustment");
    }

    [Fact]
    public async Task TargetsAreRevisionedAndProjectedLinearly()
    {
        using var f = await Fixture.Create();
        var org = f.Actor.OrganizationId;
        var owner = await OwnerAsync(f);
        var manager = await SelectedManagerAsync(f);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var month = new DateOnly(today.Year, today.Month, 1);
        var input = new TargetInput { Period = "month", PeriodStart = month, Currency = "PKR", TargetCents = 10_000, ExpectedRevision = 0 };

        await AssertStatus(403, () => manager.SaveTargetAsync(org, input, Key(), default));
        await AssertStatus(400, () => owner.SaveTargetAsync(org, new() { Period = "year", PeriodStart = month.Month == 1 ? month.AddMonths(1) : month, Currency = "PKR", TargetCents = 1 }, Key(), default));
        var created = Assert.IsType<TargetView>((await owner.SaveTargetAsync(org, input, Key(), default)).data);
        Assert.Equal(1, created.Revision);
        await AssertStatus(409, () => owner.SaveTargetAsync(org, input, Key(), default));
        input.ExpectedRevision = 1; input.TargetCents = 20_000;
        Assert.Equal((2L, 20_000L), ((TargetView)(await owner.SaveTargetAsync(org, input, Key(), default)).data!).Let(x => (x.Revision, x.TargetCents)));
        Assert.Single(Assert.IsType<TargetView[]>((await owner.TargetsAsync(org, new(), default)).data));
        Assert.Empty(Assert.IsType<TargetView[]>((await manager.TargetsAsync(org, new(), default)).data));

        await CompleteCashSaleAsync(f);
        var progress = Assert.IsType<TargetProgressView>((await owner.TargetProgressAsync(org, new() { Period = "month" }, default)).data);
        Assert.Equal((250L, 20_000L, "linear-run-rate"), (progress.ActualCents, progress.TargetCents!.Value, progress.Method));
        Assert.InRange(progress.ElapsedBasisPoints, 1, 10_000);
        Assert.Equal(250L * 10_000 / progress.ElapsedBasisPoints, progress.ProjectedCents);
        Assert.Equal(250 * 10_000 / 20_000, progress.AttainmentBasisPoints);

        var past = Assert.IsType<TargetProgressView>((await owner.TargetProgressAsync(org, new() { Period = "year", PeriodStart = new DateOnly(today.Year - 1, 1, 1) }, default)).data);
        Assert.Equal((0L, 0L, 10_000, (long?)null), (past.ActualCents, past.ProjectedCents, past.ElapsedBasisPoints, past.TargetCents));
    }

    [Fact]
    public async Task StoreHealthAndManualDiscountListUseExistingRecords()
    {
        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f);
        var manager = await SelectedManagerAsync(f);
        var health = Assert.IsType<StoreHealthView>((await manager.StoreHealthAsync(f.Store.Id, default)).data);
        var register = Assert.Single(health.Registers);
        Assert.Equal((f.Register.Id, 1), (register.RegisterId, health.OpenShifts));
        Assert.NotNull(health.LastSaleAt);
        Assert.Equal(("thrive-catalog-sync", "not-integrated"), (health.Integrations[0].Name, health.Integrations[0].Status));

        await ActiveDiscountAsync(f, new() { Name = "Staff", Benefit = new UnifiedPOS.Application.DTOs.DiscountDTO.Percentage { BasisPoints = 500 }, Application = new() { Method = "manual" } });
        await ActiveDiscountAsync(f, Automatic(new UnifiedPOS.Application.DTOs.DiscountDTO.Percentage { BasisPoints = 1000 }));
        var options = Assert.IsType<ManualDiscountOption[]>((await f.Service.ManualDiscountsAsync(f.Register.Id, default)).data);
        var option = Assert.Single(options);
        Assert.Equal(("Staff", 500, "PKR"), (option.Name, option.BasisPoints!.Value, option.Currency));
        Assert.Single(Assert.IsType<ManualDiscountOption[]>((await manager.ManualDiscountsAsync(f.Register.Id, default)).data));
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        await AssertStatus(403, () => f.For(platform.User, platform.Session).ManualDiscountsAsync(f.Register.Id, default));

        var discounts = Assert.IsType<DiscountReportView>((await manager.DiscountReportAsync(f.Actor.OrganizationId, LastDay(), default)).data);
        Assert.Empty(discounts.Rows);
    }
}

internal static class TestValueExtensions
{
    public static TResult Let<T, TResult>(this T value, Func<T, TResult> map) => map(value);
}
