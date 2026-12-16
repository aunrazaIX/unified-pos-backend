using System.Text;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private const string KarachiZone = "Asia/Karachi";

    // Completed sales are immutable, so a seeded sale is saved as an unfinished draft (with its lines) and then completed at the given instant.
    private static async Task<Guid> SeedCompletedSaleAsync(Fixture f, DateTime completedOn, long totalCents, Guid? storeId = null, Guid? registerId = null,
        string currency = "PKR", int quantity = 1)
    {
        var sale = new CheckoutDraft { OrganizationId = f.Actor.OrganizationId, StoreId = storeId ?? f.Store.Id, RegisterId = registerId ?? f.Register.Id,
            CashierId = f.Actor.Id, Currency = currency, CashierName = "cashier", RegisterName = "Register", TotalCents = totalCents, SubtotalCents = totalCents, LineCount = 1 };
        sale.Lines.Add(new CheckoutDraftLine { CheckoutDraftId = sale.Id, ProductId = f.Product.Id, Name = f.Product.Name, Sku = f.Product.Sku, Quantity = quantity, UnitPriceCents = totalCents / quantity });
        f.Context.Add(sale);
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var saved = await f.Context.Set<CheckoutDraft>().SingleAsync(x => x.Id == sale.Id);
        saved.CompletedOn = completedOn;
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        return sale.Id;
    }

    private static async Task<(Location Store, Register Register)> AddKarachiStoreAsync(Fixture f)
    {
        var store = new Location { OrganizationId = f.Actor.OrganizationId, Name = "Karachi", IsActive = true, TimeZoneId = KarachiZone };
        var register = new Register { LocationId = store.Id, Name = "Karachi register", IsActive = true };
        f.Context.AddRange(store, register);
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        return (store, register);
    }

    private static string Csv(CsvFile file) => Encoding.UTF8.GetString(file.Content);

    [Fact]
    public async Task SalesReportCountsSplitAndUntenderedSalesWithoutChangingTenderTotals()
    {
        using var f = await Fixture.Create();
        await f.Service.CompleteDraftAsync(await SavedDraftAsync(f), Tenders(
            new() { Method = AlphaService.CashTender, AmountCents = 150, CashReceivedCents = 150 },
            new() { Method = AlphaService.ExternalCardTender, AmountCents = 100 }), Key(), default);
        await f.Service.CompleteDraftAsync(await SavedDraftAsync(f), new() { ExpectedRevision = 1 }, Key(), default);
        await CompleteCashSaleAsync(f);
        await SeedCompletedSaleAsync(f, DateTime.UtcNow.Date.AddHours(1), 900, currency: "USD", quantity: 3);
        var owner = await OwnerAsync(f);

        var report = Assert.IsType<SalesReportView>((await owner.SalesReportAsync(f.Actor.OrganizationId, Today(), default)).data);
        var pkr = Assert.Single(report.Totals, x => x.Currency == "PKR");
        Assert.Equal((3, 1, 250L, 1, 250L, 6L), (pkr.TransactionCount, pkr.SplitTenderCount, pkr.SplitTenderCents, pkr.UntenderedCount, pkr.UntenderedCents, pkr.UnitCount));
        // Split cash and card parts still land in cashCents and cardCents; the legacy sale keeps its planned split.
        Assert.Equal((150L + 200L + 250L, 100L + 50L), (pkr.CashCents, pkr.CardCents));
        var pkrDay = Assert.Single(report.Rows, x => x.Currency == "PKR");
        Assert.Equal((1, 1, 6L), (pkrDay.SplitTenderCount, pkrDay.UntenderedCount, pkrDay.UnitCount));
        var usd = Assert.Single(report.Totals, x => x.Currency == "USD");
        Assert.Equal((0, 1, 900L, 3L), (usd.SplitTenderCount, usd.UntenderedCount, usd.UntenderedCents, usd.UnitCount));

        var category = Assert.Single(Assert.IsType<SalesReportView>((await owner.SalesReportAsync(f.Actor.OrganizationId, Today("category"), default)).data).Rows, x => x.Currency == "PKR");
        Assert.Equal((1, 250L, 1, 250L, 6L), (category.SplitTenderCount, category.SplitTenderCents, category.UntenderedCount, category.UntenderedCents, category.UnitCount));

        var csv = Csv(await owner.ExportSalesReportAsync(f.Actor.OrganizationId, Today(), default));
        Assert.Contains("splitTenderCount,splitTenderCents,untenderedCount,untenderedCents,unitCount", csv);
        Assert.Contains(",1,250,1,250,6", csv);
    }

    [Fact]
    public async Task RefundLeavesUnitCountUnchangedAndManagerSeesOnlyPinnedStore()
    {
        using var f = await Fixture.Create();
        var sale = await CompleteCashSaleAsync(f);
        var (karachi, karachiRegister) = await AddKarachiStoreAsync(f);
        await SeedCompletedSaleAsync(f, DateTime.UtcNow.Date.AddHours(2), 500, karachi.Id, karachiRegister.Id, quantity: 5);
        var manager = await SelectedManagerAsync(f);
        var lineId = (await f.Context.Set<CheckoutDraftLine>().SingleAsync(x => x.CheckoutDraftId == sale.Id)).Id;
        await manager.RefundSaleAsync(sale.Id, new() { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Damaged", Method = AlphaService.CashTender }, Key(), default);

        var pinned = Assert.Single(Assert.IsType<SalesReportView>((await manager.SalesReportAsync(f.Actor.OrganizationId, Today(), default)).data).Totals);
        Assert.Equal((2L, 125L, 0, 0), (pinned.UnitCount, pinned.RefundCents, pinned.SplitTenderCount, pinned.UntenderedCount));
        var owner = await OwnerAsync(f);
        Assert.Equal(7L, Assert.Single(Assert.IsType<SalesReportView>((await owner.SalesReportAsync(f.Actor.OrganizationId, Today(), default)).data).Totals).UnitCount);
    }

    [Fact]
    public async Task PeakHourTiesGoToEarliestHourAndOnlyEntityRowsCarryIt()
    {
        using var f = await Fixture.Create();
        var day = DateTime.UtcNow.Date;
        await SeedCompletedSaleAsync(f, day.AddHours(14).AddMinutes(10), 300);
        await SeedCompletedSaleAsync(f, day.AddHours(9).AddMinutes(10), 300);
        var owner = await OwnerAsync(f);

        foreach (var groupBy in new[] { "store", "register", "cashier" })
        {
            var report = Assert.IsType<SalesReportView>((await owner.SalesReportAsync(f.Actor.OrganizationId, Today(groupBy), default)).data);
            var row = Assert.Single(report.Rows);
            Assert.Equal(((int?)9, (long?)300), (row.PeakHour, row.PeakHourNetSalesCents));
            Assert.Null(Assert.Single(report.Totals).PeakHour);
            Assert.Null(Assert.Single(report.Totals).PeakHourNetSalesCents);
        }
        foreach (var groupBy in new[] { "day", "hour", "category" })
            Assert.All(Assert.IsType<SalesReportView>((await owner.SalesReportAsync(f.Actor.OrganizationId, Today(groupBy), default)).data).Rows,
                x => Assert.Equal(((int?)null, (long?)null), (x.PeakHour, x.PeakHourNetSalesCents)));
    }

    [Fact]
    public async Task PeakHourUsesEachSaleStoreZoneForCrossZoneCashier()
    {
        using var f = await Fixture.Create();
        var day = DateTime.UtcNow.Date;
        var (karachi, karachiRegister) = await AddKarachiStoreAsync(f);
        // 10:15 UTC in the UTC store, and 05:15 UTC (10:15 Asia/Karachi, UTC+5) in the Karachi store.
        await SeedCompletedSaleAsync(f, day.AddHours(10).AddMinutes(15), 200);
        await SeedCompletedSaleAsync(f, day.AddHours(5).AddMinutes(15), 300, karachi.Id, karachiRegister.Id);
        var owner = await OwnerAsync(f);

        var cashier = Assert.Single(Assert.IsType<SalesReportView>((await owner.SalesReportAsync(f.Actor.OrganizationId, Today("cashier"), default)).data).Rows);
        Assert.Equal((f.Actor.Id.ToString(), (int?)10, (long?)500), (cashier.Key, cashier.PeakHour, cashier.PeakHourNetSalesCents));

        var manager = await SelectedManagerAsync(f);
        var pinned = Assert.Single(Assert.IsType<SalesReportView>((await manager.SalesReportAsync(f.Actor.OrganizationId, Today("cashier"), default)).data).Rows);
        Assert.Equal(((int?)10, (long?)200), (pinned.PeakHour, pinned.PeakHourNetSalesCents));

        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        var query = new PlatformReportQuery { OrganizationId = f.Actor.OrganizationId, From = day, To = day.AddDays(1), GroupBy = "cashier" };
        var report = Assert.IsType<PlatformSalesReportView>((await service.PlatformSalesReportAsync(query, new(), default)).data);
        var utcRow = Assert.Single(report.Rows.Items, x => x.StoreId == f.Store.Id).Report;
        var karachiRow = Assert.Single(report.Rows.Items, x => x.StoreId == karachi.Id).Report;
        Assert.Equal(((int?)10, (long?)200), (utcRow.PeakHour, utcRow.PeakHourNetSalesCents));
        Assert.Equal(((int?)10, (long?)300), (karachiRow.PeakHour, karachiRow.PeakHourNetSalesCents));
        var total = Assert.Single(report.Totals);
        Assert.Equal(((int?)null, 2, 2L), (total.PeakHour, total.UntenderedCount, total.UnitCount));
        var csv = Csv(await service.ExportPlatformSalesReportAsync(query, default));
        Assert.Contains("splitTenderCount,splitTenderCents,untenderedCount,untenderedCents,unitCount", csv);
    }

    [Fact]
    public async Task OverviewCategoryGrowthIsNullWithoutPreviousAmount()
    {
        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f);
        var owner = await OwnerAsync(f);

        var category = Assert.Single(Assert.IsType<OverviewView>((await owner.OverviewAsync(f.Actor.OrganizationId, new() { Period = "today" }, default)).data).Categories);
        Assert.Equal((250L, 0L, (int?)null), (category.AmountCents, category.PreviousAmountCents, category.ChangeBasisPoints));

        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var activity = Assert.IsType<ActivityDashboardView>((await f.For(platform.User, platform.Session).ActivityDashboardAsync(
            new() { OrganizationId = f.Actor.OrganizationId, Period = "today" }, default)).data);
        var shared = Assert.Single(Assert.Single(activity.Currencies).Categories);
        Assert.Equal((250L, 0L, (int?)null), (shared.AmountCents, shared.PreviousAmountCents, shared.ChangeBasisPoints));
    }

    [Fact]
    public async Task OverviewCategoryGrowthComparesWithPreviousPeriod()
    {
        using var f = await Fixture.Create();
        await CompleteCashSaleAsync(f);
        var now = DateTime.UtcNow;
        var from = now.Date;
        // "today" compares with the same weekday a week earlier, up to the same time of day.
        await SeedCompletedSaleAsync(f, from.AddDays(-7) + (now - from) / 2, 100);
        var owner = await OwnerAsync(f);

        var category = Assert.Single(Assert.IsType<OverviewView>((await owner.OverviewAsync(f.Actor.OrganizationId, new() { Period = "today" }, default)).data).Categories);
        Assert.Equal((250L, 100L, (int?)15_000), (category.AmountCents, category.PreviousAmountCents, category.ChangeBasisPoints));
    }

    [SqlServerFact]
    public async Task SqlServerOrganizationSalesReportGroupsByEntity()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
        { InitialCatalog = "UnifiedPOS_AlphaTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<UnifiedPOS.Infrastructure.Databases.POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        await using var cleanup = new UnifiedPOS.Infrastructure.Databases.POSContext(options);
        try
        {
            using var f = await Fixture.Create(options);
            await CompleteCashSaleAsync(f);
            var (karachi, karachiRegister) = await AddKarachiStoreAsync(f);
            await SeedCompletedSaleAsync(f, DateTime.UtcNow.Date.AddHours(5), 300, karachi.Id, karachiRegister.Id);
            var owner = await OwnerAsync(f);
            foreach (var (groupBy, rows) in new[] { ("store", 2), ("register", 2), ("cashier", 1), ("category", 1), ("day", 1) })
            {
                var report = Assert.IsType<SalesReportView>((await owner.SalesReportAsync(f.Actor.OrganizationId, Today(groupBy), default)).data);
                Assert.Equal(rows, report.Rows.Length);
                Assert.Equal(550L, Assert.Single(report.Totals).TotalCents);
                Assert.NotEmpty((await owner.ExportSalesReportAsync(f.Actor.OrganizationId, Today(groupBy), default)).Content);
            }
            var manager = await SelectedManagerAsync(f);
            Assert.Equal(250L, Assert.Single(Assert.IsType<SalesReportView>((await manager.SalesReportAsync(f.Actor.OrganizationId, Today("cashier"), default)).data).Rows).TotalCents);
        }
        finally { await cleanup.Database.EnsureDeletedAsync(); }
    }
}
