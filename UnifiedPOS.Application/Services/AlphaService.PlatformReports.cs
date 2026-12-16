using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public async Task<ResponseMessage> PlatformTargetProgressAsync(PlatformTargetQuery query, Pagination page, CancellationToken ct)
    {
        await PlatformFiltersAsync(query.OrganizationId, query.StoreId, null, null, ct);
        if (query.Period is not ("month" or "year") || query.PeriodStart is not DateOnly start)
            throw PosException.Invalid("period and periodStart are required for target progress.");
        ValidatePeriodStart(query.Period, start);
        var targets = await PlatformTargetsPageAsync(query, page, ct);
        var storeIds = targets.Items.Where(x => x.StoreId.HasValue).Select(x => x.StoreId!.Value).Distinct().ToArray();
        var stores = await Repository.ListAsync<Location, Location>(x => storeIds.Contains(x.Id), x => x, 100, ct);
        var zones = stores.ToDictionary(x => x.Id, StoreTimeZone);
        var now = DateTime.UtcNow;
        var rows = new List<PlatformTargetProgressView>();
        foreach (var group in targets.Items.GroupBy(x => x.StoreId.HasValue ? zones[x.StoreId.Value].Id : TimeZoneInfo.Utc.Id))
        {
            var zone = group.First().StoreId.HasValue ? zones[group.First().StoreId!.Value] : TimeZoneInfo.Utc;
            var from = LocalMidnightUtc(start, zone);
            var to = LocalMidnightUtc(query.Period == "month" ? start.AddMonths(1) : start.AddYears(1), zone);
            var until = now < from ? from : now > to ? to : now;
            var scope = new ReportScope(Guid.Empty, null, null, null, from, until, true);
            var sales = until > from ? await Repository.SalesBucketsAsync(scope, "store", ct) : [];
            var refunds = until > from ? await Repository.RefundBucketsAsync(scope, "store", ct) : [];
            var elapsed = (int)((until - from).Ticks * 10_000 / (to - from).Ticks);
            foreach (var target in group)
            {
                var gross = sales.Where(x => x.OrganizationId == target.OrganizationId && x.Currency == target.Currency &&
                    (target.StoreId == null || x.StoreId == target.StoreId)).Sum(x => x.TotalCents);
                var refunded = refunds.Where(x => x.OrganizationId == target.OrganizationId && x.Currency == target.Currency &&
                    (target.StoreId == null || x.StoreId == target.StoreId)).Sum(x => x.AmountCents);
                var actual = checked(gross - refunded);
                var projected = elapsed == 0 ? 0 : elapsed == 10_000 ? actual : checked(actual * 10_000 / elapsed);
                int Attainment(long amount) => (int)Math.Clamp(amount * 10_000 / target.TargetCents, int.MinValue, int.MaxValue);
                rows.Add(new PlatformTargetProgressView(target.Id, target.OrganizationId, target.StoreId, target.Period, target.PeriodStart,
                    target.Currency, zone.Id, from, to, actual, target.TargetCents, projected, elapsed, Attainment(actual), Attainment(projected)));
            }
        }
        return ResponseMessage.Ok(new DataListResponse<PlatformTargetProgressView>(rows.OrderBy(x => x.OrganizationId).ThenBy(x => x.StoreId).ThenBy(x => x.Currency).ToArray(),
            targets.TotalCount, page.CurrentPage, page.PageSize));
    }

    private const int MaximumPlatformExportRows = 50_000;

    public async Task<CsvFile> ExportPlatformSalesReportAsync(PlatformReportQuery query, CancellationToken ct)
    {
        var report = await BuildPlatformSalesReportAsync(query, new Pagination { CurrentPage = 1, PageSize = MaximumPlatformExportRows }, ct);
        if (report.Rows.TotalCount > MaximumPlatformExportRows) throw PosException.Invalid("Export exceeds 50,000 rows. Narrow the filters.");
        var content = CsvExport.Build(["organizationId", "storeId", "groupBy", "key", "label", "currency", "transactionCount", "totalCents", "refundCents", "netSalesCents", "averageBasketCents", "costCents", "grossMarginCents",
                "splitTenderCount", "splitTenderCents", "untenderedCount", "untenderedCents", "unitCount"],
            report.Rows.Items.Select(x => (IReadOnlyList<object?>)[x.OrganizationId, x.StoreId, report.GroupBy, x.Report.Key, x.Report.Label, x.Report.Currency,
                x.Report.TransactionCount, x.Report.TotalCents, x.Report.RefundCents, x.Report.NetSalesCents, x.Report.AverageBasketCents, x.Report.CostCents, x.Report.GrossMarginCents,
                x.Report.SplitTenderCount, x.Report.SplitTenderCents, x.Report.UntenderedCount, x.Report.UntenderedCents, x.Report.UnitCount]));
        return new CsvFile(content, $"platform-sales-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.csv");
    }

    public async Task<CsvFile> ExportPlatformTopProductsAsync(PlatformReportQuery query, CancellationToken ct)
    {
        var scope = await PlatformReportScopeAsync(query, ct);
        var page = await Repository.PlatformTopProductsAsync(scope, query.Currency, new Pagination { CurrentPage = 1, PageSize = MaximumPlatformExportRows }, ct);
        if (page.TotalCount > MaximumPlatformExportRows) throw PosException.Invalid("Export exceeds 50,000 rows. Narrow the filters.");
        var content = CsvExport.Build(["organizationId", "storeId", "productId", "name", "sku", "currency", "quantity", "amountCents"],
            page.Items.Select(x => (IReadOnlyList<object?>)[x.OrganizationId, x.StoreId, x.ProductId, x.Name, x.Sku, x.Currency, x.Quantity, x.AmountCents]));
        return new CsvFile(content, $"platform-top-products-{scope.From:yyyyMMdd}-{scope.To:yyyyMMdd}.csv");
    }

    public async Task<ResponseMessage> PlatformExceptionsAsync(PlatformExceptionQuery query, Pagination page, CancellationToken ct)
    {
        await PlatformFiltersAsync(query.OrganizationId, query.StoreId, null, null, ct);
        if (query.Days is < 1 or > 31) throw PosException.Invalid("days must be 1–31.");
        return ResponseMessage.Ok(await Repository.PlatformExceptionsAsync(query.OrganizationId, query.StoreId, query.Currency,
            DateTime.UtcNow, query.Days, page, ct));
    }

    public async Task<ResponseMessage> PlatformTargetsAsync(PlatformTargetQuery query, Pagination page, CancellationToken ct)
    {
        await PlatformFiltersAsync(query.OrganizationId, query.StoreId, null, null, ct);
        return ResponseMessage.Ok(await PlatformTargetsPageAsync(query, page, ct));
    }

    private Task<DataListResponse<TargetView>> PlatformTargetsPageAsync(PlatformTargetQuery query, Pagination page, CancellationToken ct) =>
        Repository.PageAsync<RevenueTarget, TargetView>(x =>
                (query.OrganizationId == null || x.OrganizationId == query.OrganizationId) &&
                (query.StoreId == null || x.StoreId == query.StoreId) &&
                (query.Period == null || x.Period == query.Period) &&
                (query.PeriodStart == null || x.PeriodStart == query.PeriodStart) &&
                (query.Currency == null || x.Currency == query.Currency),
            x => new TargetView(x.Id, x.OrganizationId, x.StoreId, x.Period, x.PeriodStart, x.Currency, x.TargetCents, x.Revision, x.ModifiedOn), page, ct);

    public async Task<ResponseMessage> PlatformCustomerReportAsync(PlatformReportQuery query, Pagination page, CancellationToken ct)
    {
        var scope = await PlatformReportScopeAsync(query, ct);
        var stats = await Repository.CustomerStatsAsync(scope, query.Currency, ct);
        return ResponseMessage.Ok(new PlatformCustomerReportView(scope.From, scope.To, stats.Identified, stats.Anonymous,
            stats.New, stats.Customers - stats.New, await Repository.PlatformCustomersAsync(scope, query.Currency, page, ct)));
    }

    public async Task<ResponseMessage> PlatformDiscountReportAsync(PlatformReportQuery query, Pagination page, CancellationToken ct)
    {
        var scope = await PlatformReportScopeAsync(query, ct);
        var rows = (await Repository.DiscountUsageAsync(scope, ct)).Where(x => query.Currency == null || x.Currency == query.Currency).ToArray();
        var totals = rows.GroupBy(x => x.Currency).OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new CurrencyDiscountTotal(x.Key, x.Sum(y => y.Uses), x.Sum(y => y.AmountCents))).ToArray();
        var start = (page.CurrentPage - 1) * page.PageSize;
        return ResponseMessage.Ok(new PlatformDiscountReportView(scope.From, scope.To,
            new DataListResponse<DiscountReportRow>(rows.Skip(start).Take(page.PageSize).ToArray(), rows.Length, page.CurrentPage, page.PageSize),
            totals, await Repository.ManualApprovalsAsync(scope, ct)));
    }

    public async Task<ResponseMessage> PlatformTopProductsAsync(PlatformReportQuery query, Pagination page, CancellationToken ct)
    {
        var scope = await PlatformReportScopeAsync(query, ct);
        return ResponseMessage.Ok(new PlatformTopProductsView(scope.From, scope.To,
            await Repository.PlatformTopProductsAsync(scope, query.Currency, page, ct)));
    }

    private async Task<ReportScope> PlatformReportScopeAsync(PlatformReportQuery query, CancellationToken ct)
    {
        await PlatformFiltersAsync(query.OrganizationId, query.StoreId, query.RegisterId, query.CashierId, ct);
        if (query.From is not DateTime fromValue || query.To is not DateTime toValue) throw PosException.Invalid("from and to are required.");
        var from = Utc(fromValue); var to = Utc(toValue);
        if (from >= to || to - from > TimeSpan.FromDays(MaximumReportDays)) throw PosException.Invalid("Invalid report range.");
        return new ReportScope(query.OrganizationId ?? Guid.Empty, query.StoreId, query.RegisterId, query.CashierId, from, to, true);
    }

    public async Task<ResponseMessage> PlatformSalesReportAsync(PlatformReportQuery query, Pagination page, CancellationToken ct) =>
        ResponseMessage.Ok(await BuildPlatformSalesReportAsync(query, page, ct));

    private async Task<PlatformSalesReportView> BuildPlatformSalesReportAsync(PlatformReportQuery query, Pagination page, CancellationToken ct)
    {
        if (!ReportGroups.Contains(query.GroupBy)) throw PosException.Invalid("Invalid groupBy.");
        var scope = await PlatformReportScopeAsync(query, ct);
        var from = scope.From; var to = scope.To;
        var timed = query.GroupBy is "day" or "hour";
        var grouping = timed ? "slot" : query.GroupBy;
        string Fold(string key) => timed ? LocalBucket(key, TimeZoneInfo.Utc, query.GroupBy) : key;
        var sales = (await Repository.SalesBucketsAsync(scope, grouping, ct)).Where(x => query.Currency == null || x.Currency == query.Currency)
            .GroupBy(x => (x.OrganizationId, x.StoreId, x.Currency, Key: Fold(x.Key)))
            .ToDictionary(x => x.Key, x => Combine(x));
        var refunds = (await Repository.RefundBucketsAsync(scope, grouping, ct)).Where(x => query.Currency == null || x.Currency == query.Currency)
            .GroupBy(x => (x.OrganizationId, x.StoreId, x.Currency, Key: Fold(x.Key)))
            .ToDictionary(x => x.Key, x => new RefundBucket(x.Key.Currency, x.Key.Key, x.Sum(y => y.AmountCents), x.Sum(y => y.RefundCount), x.Sum(y => y.VoidCount)));
        var keys = sales.Keys.Union(refunds.Keys).ToArray();
        var names = timed ? new Dictionary<Guid, string>() : await Repository.NamesAsync(query.GroupBy, keys.Select(x => Guid.Parse(x.Key)).Distinct().ToArray(), ct);
        var peaks = PeakHourGroups.Contains(query.GroupBy)
            ? await PeakHoursAsync(scope, query.GroupBy, x => ((Guid?)x.OrganizationId, (Guid?)x.StoreId, x.Currency, x.Key), ct) : null;
        var rows = keys.OrderBy(x => x.OrganizationId).ThenBy(x => x.StoreId).ThenBy(x => x.Key, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal)
            .Select(x => new PlatformSalesReportRow(x.OrganizationId ?? query.OrganizationId ?? Guid.Empty, x.StoreId ?? query.StoreId ?? Guid.Empty,
                WithPeak(ReportRow(x.Key, timed ? x.Key : names.GetValueOrDefault(Guid.Parse(x.Key), x.Key), x.Currency,
                    sales.GetValueOrDefault(x), refunds.GetValueOrDefault(x), null), peaks, x))).ToArray();
        var totals = rows.GroupBy(x => x.Report.Currency).OrderBy(x => x.Key, StringComparer.Ordinal).Select(g =>
        {
            var totalSales = new SalesBucket(g.Key, "total", g.Sum(x => x.Report.TransactionCount), g.Sum(x => x.Report.TotalCents),
                g.Sum(x => x.Report.SubtotalCents), g.Sum(x => x.Report.TaxCents), g.Sum(x => x.Report.CashCents), g.Sum(x => x.Report.CardCents),
                g.All(x => x.Report.DiscountCents.HasValue) ? g.Sum(x => x.Report.DiscountCents) : null,
                g.All(x => x.Report.DiscountedSalesCount.HasValue) ? g.Sum(x => x.Report.DiscountedSalesCount) : null,
                g.Sum(x => x.Report.CostCents ?? 0), g.Count(x => x.Report.CostCents.HasValue), g.Count(x => x.Report.CostCents == null), 0, 0,
                SplitTenderCount: g.Sum(x => x.Report.SplitTenderCount), SplitTenderCents: g.Sum(x => x.Report.SplitTenderCents),
                UntenderedCount: g.Sum(x => x.Report.UntenderedCount), UntenderedCents: g.Sum(x => x.Report.UntenderedCents), UnitCount: g.Sum(x => x.Report.UnitCount));
            var refund = new RefundBucket(g.Key, "total", g.Sum(x => x.Report.RefundCents), g.Sum(x => x.Report.RefundCount), g.Sum(x => x.Report.VoidCount));
            return ReportRow("total", "Total", g.Key, totalSales, refund, null);
        }).ToArray();
        var start = (page.CurrentPage - 1) * page.PageSize;
        return new PlatformSalesReportView(from, to, query.GroupBy, "UTC",
            new DataListResponse<PlatformSalesReportRow>(rows.Skip(start).Take(page.PageSize).ToArray(), rows.Length, page.CurrentPage, page.PageSize), totals);
    }
    private async Task PlatformFiltersAsync(Guid? organizationId, Guid? storeId, Guid? registerId, Guid? cashierId, CancellationToken ct)
    {
        await ActorAsync(ct);
        if (!Platform) throw PosException.Forbidden();
        if (organizationId.HasValue) await OrganizationScopeAsync(organizationId.Value, ct);
        Location? store = null;
        if (storeId.HasValue)
        {
            store = await Repository.FindAsync<Location>(x => x.Id == storeId.Value, ct) ?? throw PosException.Missing();
            if (organizationId.HasValue && store.OrganizationId != organizationId.Value) throw PosException.Invalid("storeId does not belong to organizationId.");
        }
        if (registerId.HasValue)
        {
            var register = await Repository.FindAsync<Register>(x => x.Id == registerId.Value, ct) ?? throw PosException.Missing();
            if (storeId.HasValue && register.LocationId != storeId.Value) throw PosException.Invalid("registerId does not belong to storeId.");
            if (organizationId.HasValue && store == null &&
                !await Repository.AnyAsync<Location>(x => x.Id == register.LocationId && x.OrganizationId == organizationId.Value, ct))
                throw PosException.Invalid("registerId does not belong to organizationId.");
        }
        if (cashierId.HasValue)
        {
            var cashier = await Repository.FindAsync<User>(x => x.Id == cashierId.Value, ct) ?? throw PosException.Missing();
            if (organizationId.HasValue && cashier.OrganizationId != organizationId.Value) throw PosException.Invalid("cashierId does not belong to organizationId.");
            if (store != null && cashier.OrganizationId != store.OrganizationId) throw PosException.Invalid("cashierId does not belong to storeId.");
        }
    }
}
