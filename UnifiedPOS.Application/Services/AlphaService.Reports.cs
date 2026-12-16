using System.Globalization;
using System.Linq.Expressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private const int MaximumReportDays = 366;
    private static readonly string[] ReportGroups = ["day", "hour", "store", "register", "cashier", "category"];
    private static readonly string[] PeakHourGroups = ["store", "register", "cashier"];
    private const int HoursPerDay = 24;

    public async Task<ResponseMessage> SalesReportAsync(Guid organizationId, ReportQuery query, CancellationToken ct) =>
        ResponseMessage.Ok(await BuildSalesReportAsync(organizationId, query, ct));

    public async Task<ResponseMessage> TopProductsAsync(Guid organizationId, ReportQuery query, CancellationToken ct) =>
        ResponseMessage.Ok(await BuildTopProductsAsync(organizationId, query, ct));

    public async Task<CsvFile> ExportSalesReportAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        var report = await BuildSalesReportAsync(organizationId, query, ct);
        // Totals follow the rows with key "total"; empty cells mean unknown (for example cost with uncosted lines).
        var content = CsvExport.Build(["groupBy", "timeZoneId", "key", "label", "currency", "transactionCount", "totalCents", "subtotalCents", "taxCents", "cashCents", "cardCents", "averageBasketCents",
                "discountCents", "discountedSalesCount", "costCents", "grossMarginCents", "costCoverageBasisPoints", "refundCents", "refundCount", "voidCount", "netSalesCents", "averageCheckoutSeconds", "activeRegisterMinutes",
                "splitTenderCount", "splitTenderCents", "untenderedCount", "untenderedCents", "unitCount"],
            report.Rows.Concat(report.Totals).Select(x => (IReadOnlyList<object?>)[report.GroupBy, report.TimeZoneId, x.Key, x.Label, x.Currency, x.TransactionCount, x.TotalCents, x.SubtotalCents, x.TaxCents,
                x.CashCents, x.CardCents, x.AverageBasketCents, x.DiscountCents, x.DiscountedSalesCount, x.CostCents, x.GrossMarginCents, x.CostCoverageBasisPoints, x.RefundCents,
                x.RefundCount, x.VoidCount, x.NetSalesCents, x.AverageCheckoutSeconds, x.ActiveRegisterMinutes,
                x.SplitTenderCount, x.SplitTenderCents, x.UntenderedCount, x.UntenderedCents, x.UnitCount]));
        return new CsvFile(content, $"sales-{report.GroupBy}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.csv");
    }

    public async Task<CsvFile> ExportTopProductsAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        var report = await BuildTopProductsAsync(organizationId, query, ct);
        var content = CsvExport.Build(["productId", "name", "sku", "currency", "quantity", "amountCents"],
            report.Rows.Select(x => (IReadOnlyList<object?>)[x.ProductId, x.Name, x.Sku, x.Currency, x.Quantity, x.AmountCents]));
        return new CsvFile(content, $"top-products-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.csv");
    }

    public async Task<ResponseMessage> StoreSummaryAsync(Guid storeId, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        var zone = StoreTimeZone(store);
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
        var (start, end) = BusinessDayWindow(today, zone);
        var sales = await Repository.CompletedTotalsAsync(x => x.StoreId == storeId && x.CompletedOn >= start && x.CompletedOn < end, ct);
        var onlineSince = now - RegisterOnlineWindow;
        var stock = await Repository.StockCountsAsync(store.OrganizationId, storeId, ct);
        return ResponseMessage.Ok(new StoreSummaryView(storeId, zone.Id, today, sales.Select(x => new CurrencyAmount(x.Currency, x.SalesCount, x.TotalCents)).ToArray(),
            await Repository.CountAsync<CheckoutDraft>(x => x.StoreId == storeId && x.CompletedOn == null && x.DeletedOn == null, ct),
            await Repository.CountAsync<CashShift>(x => x.StoreId == storeId && x.ClosedOn == null, ct),
            await Repository.CountAsync<Register>(x => x.LocationId == storeId && x.IsActive, ct),
            await Repository.CountAsync<Register>(x => x.LocationId == storeId && x.IsActive && x.LastSeenAt >= onlineSince, ct),
            stock.Low, stock.Out));
    }

    public async Task<ResponseMessage> PlatformSummaryAsync(Pagination page, CancellationToken ct)
    {
        await ActorAsync(ct);
        if (!Platform) throw PosException.Forbidden();
        return ResponseMessage.Ok(await Repository.PlatformSummaryAsync(OrgId, DateTime.UtcNow.Date, page, ct));
    }

    private const int MaximumOnlineSpans = 50_000;

    private async Task<SalesReportView> BuildSalesReportAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        if (!ReportGroups.Contains(query.GroupBy)) throw PosException.Invalid("groupBy must be day, hour, store, register, cashier or category.");
        var scope = await ReportScopeAsync(organizationId, query, ct);
        var zone = await ReportZoneAsync(scope, ct);
        var timed = query.GroupBy is "day" or "hour";
        var grouping = timed ? "slot" : query.GroupBy;
        string Fold(string key) => timed ? LocalBucket(key, zone, query.GroupBy) : key;

        var sales = (await Repository.SalesBucketsAsync(scope, grouping, ct)).GroupBy(x => (x.Currency, Key: Fold(x.Key))).ToDictionary(g => g.Key, g => Combine(g));
        var refunds = (await Repository.RefundBucketsAsync(scope, grouping, ct)).GroupBy(x => (x.Currency, Key: Fold(x.Key)))
            .ToDictionary(g => g.Key, g => new RefundBucket(g.Key.Currency, g.Key.Key, g.Sum(x => x.AmountCents), g.Sum(x => x.RefundCount), g.Sum(x => x.VoidCount)));
        var minutes = query.GroupBy is "hour" or "register" ? await ActiveMinutesAsync(scope, zone, query.GroupBy, ct) : null;
        var keys = sales.Keys.Union(refunds.Keys).ToArray();
        var labels = timed ? new Dictionary<Guid, string>() : await Repository.NamesAsync(query.GroupBy, keys.Select(x => Guid.Parse(x.Key)).Distinct().ToArray(), ct);
        var peaks = PeakHourGroups.Contains(query.GroupBy) ? await PeakHoursAsync(scope, query.GroupBy, x => (x.Currency, x.Key), ct) : null;
        var rows = keys.OrderBy(x => x.Key, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal)
            .Select(k => WithPeak(ReportRow(k.Key, timed ? k.Key : labels.GetValueOrDefault(Guid.Parse(k.Key), k.Key), k.Currency, sales.GetValueOrDefault(k), refunds.GetValueOrDefault(k),
                minutes == null ? null : minutes.GetValueOrDefault(k.Key)), peaks, k))
            .ToArray();
        var totalSales = await Repository.SalesBucketsAsync(scope, "total", ct);
        var totalRefunds = await Repository.RefundBucketsAsync(scope, "total", ct);
        var totals = totalSales.Select(x => x.Currency).Union(totalRefunds.Select(x => x.Currency)).Order(StringComparer.Ordinal)
            .Select(currency => ReportRow("total", "Total", currency, totalSales.SingleOrDefault(x => x.Currency == currency), totalRefunds.SingleOrDefault(x => x.Currency == currency),
                minutes == null ? null : minutes.Values.Sum())).ToArray();
        return new SalesReportView(organizationId, scope.From, scope.To, query.GroupBy, rows, totals, zone.Id);
    }

    private static SalesBucket Combine(IEnumerable<SalesBucket> buckets)
    {
        var items = buckets.ToArray();
        var first = items[0];
        return new(first.Currency, first.Key, items.Sum(x => x.TransactionCount), items.Sum(x => x.TotalCents), items.Sum(x => x.SubtotalCents), items.Sum(x => x.TaxCents),
            items.Sum(x => x.CashCents), items.Sum(x => x.CardCents), items.All(x => x.DiscountCents.HasValue) ? items.Sum(x => x.DiscountCents) : null,
            items.All(x => x.DiscountedSalesCount.HasValue) ? items.Sum(x => x.DiscountedSalesCount) : null, items.Sum(x => x.CostCents), items.Sum(x => x.LineCount),
            items.Sum(x => x.UncostedLineCount), items.Sum(x => x.CheckoutSecondsTotal), items.Sum(x => x.TimedSalesCount),
            SplitTenderCount: items.Sum(x => x.SplitTenderCount), SplitTenderCents: items.Sum(x => x.SplitTenderCents),
            UntenderedCount: items.Sum(x => x.UntenderedCount), UntenderedCents: items.Sum(x => x.UntenderedCents), UnitCount: items.Sum(x => x.UnitCount));
    }

    private static SalesReportRow WithPeak<TKey>(SalesReportRow row, IReadOnlyDictionary<TKey, (int Hour, long NetCents)>? peaks, TKey key) where TKey : notnull =>
        peaks != null && peaks.TryGetValue(key, out var peak) ? row with { PeakHour = peak.Hour, PeakHourNetSalesCents = peak.NetCents } : row;

    // Each slot is converted with its own store's zone, so a cashier working in two zones is measured in the local hour of each sale.
    // Only hours with activity compete; ties go to the earliest hour; a key with no completed sale has no peak.
    private async Task<Dictionary<TKey, (int Hour, long NetCents)>> PeakHoursAsync<TKey>(ReportScope scope, string grouping, Func<HourlyNetBucket, TKey> keyOf, CancellationToken ct)
        where TKey : notnull
    {
        var buckets = await Repository.HourlyNetBucketsAsync(scope, grouping, ct);
        var storeIds = buckets.Select(x => x.StoreId).Distinct().ToArray();
        var zones = storeIds.Length == 0 ? new Dictionary<Guid, TimeZoneInfo>()
            : (await Repository.ListAsync<Location, Location>(x => storeIds.Contains(x.Id), x => x, storeIds.Length, ct)).ToDictionary(x => x.Id, StoreTimeZone);
        var hours = new Dictionary<TKey, (long[] Net, bool[] Active, int Sales)>();
        foreach (var bucket in buckets)
        {
            var key = keyOf(bucket);
            var entry = hours.TryGetValue(key, out var existing) ? existing : (Net: new long[HoursPerDay], Active: new bool[HoursPerDay], Sales: 0);
            var hour = LocalTime(bucket.Slot, zones.GetValueOrDefault(bucket.StoreId, TimeZoneInfo.Utc)).Hour;
            entry.Net[hour] = checked(entry.Net[hour] + bucket.SalesCents - bucket.RefundCents);
            entry.Active[hour] = true;
            hours[key] = (entry.Net, entry.Active, entry.Sales + bucket.SalesCount);
        }
        var peaks = new Dictionary<TKey, (int Hour, long NetCents)>();
        foreach (var (key, entry) in hours)
        {
            if (entry.Sales == 0) continue;
            var best = -1;
            for (var hour = 0; hour < HoursPerDay; hour++)
                if (entry.Active[hour] && (best < 0 || entry.Net[hour] > entry.Net[best])) best = hour;
            peaks[key] = (best, entry.Net[best]);
        }
        return peaks;
    }

    // Day and hour buckets use the store's zone when the report is pinned to one store, otherwise UTC; the response names the zone.
    private async Task<TimeZoneInfo> ReportZoneAsync(ReportScope scope, CancellationToken ct) => scope.StoreId is Guid storeId &&
        await Repository.FindAsync<Location>(x => x.Id == storeId, ct) is { } store ? StoreTimeZone(store) : TimeZoneInfo.Utc;

    private static string LocalBucket(string slotKey, TimeZoneInfo zone, string groupBy)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.Parse(slotKey, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal), zone);
        return groupBy == "day" ? local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : local.ToString("yyyy-MM-dd'T'HH':00'", CultureInfo.InvariantCulture);
    }

    // Online minutes come from heartbeat intervals clipped to the report range; register rows by register, hour rows by local hour.
    private async Task<Dictionary<string, int>> ActiveMinutesAsync(ReportScope scope, TimeZoneInfo zone, string groupBy, CancellationToken ct)
    {
        var seconds = new Dictionary<string, double>();
        foreach (var span in await Repository.OnlineSpansAsync(scope, MaximumOnlineSpans, ct))
        {
            var start = span.StartedOn < scope.From ? scope.From : span.StartedOn;
            var end = span.LastSeenOn > scope.To ? scope.To : span.LastSeenOn;
            if (end <= start) continue;
            if (groupBy == "register") { seconds[span.RegisterId.ToString()] = seconds.GetValueOrDefault(span.RegisterId.ToString()) + (end - start).TotalSeconds; continue; }
            for (var cursor = start; cursor < end;)
            {
                var hourEnd = new DateTime(cursor.Year, cursor.Month, cursor.Day, cursor.Hour, 0, 0, DateTimeKind.Utc).AddHours(1);
                var sliceEnd = hourEnd < end ? hourEnd : end;
                // Quarter-hour zones (for example UTC+5:45) need the slice's own local hour.
                var key = LocalBucket(DateTime.SpecifyKind(cursor, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture), zone, "hour");
                var localHourEnd = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Parse(key, CultureInfo.InvariantCulture).AddHours(1), DateTimeKind.Unspecified), zone);
                if (localHourEnd > cursor && localHourEnd < sliceEnd) sliceEnd = localHourEnd;
                seconds[key] = seconds.GetValueOrDefault(key) + (sliceEnd - cursor).TotalSeconds;
                cursor = sliceEnd;
            }
        }
        return seconds.ToDictionary(x => x.Key, x => (int)(x.Value / 60));
    }

    private async Task<TopProductsView> BuildTopProductsAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        if (query.Limit is < 1 or > 50) throw PosException.Invalid("limit must be 1–50.");
        var scope = await ReportScopeAsync(organizationId, query, ct);
        return new TopProductsView(organizationId, scope.From, scope.To, (await Repository.TopProductsAsync(SaleFilter(scope), query.Limit, ct)).ToArray());
    }

    // Owner/Admin and Platform report on the organization; a Manager is pinned to the selected store; Cashiers have no reports.
    private async Task<ReportScope> ReportScopeAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        var storeId = await ReportStoreAsync(organizationId, query.StoreId, ct);
        if (query.From is not DateTime fromValue || query.To is not DateTime toValue) throw PosException.Invalid("from and to are required ISO-8601 instants.");
        var from = Utc(fromValue); var to = Utc(toValue);
        if (from >= to || to - from > TimeSpan.FromDays(MaximumReportDays)) throw PosException.Invalid("from must be before to, and the range at most 366 days.");
        return new ReportScope(organizationId, storeId, query.RegisterId, query.CashierId, from, to);
    }

    private async Task<Guid?> ReportStoreAsync(Guid organizationId, Guid? requestedStoreId, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        var storeId = requestedStoreId;
        if (request.Role == UserRole.Manager)
        {
            var selected = await SelectedStoreAsync(ct);
            if (storeId.HasValue && storeId != selected) throw PosException.Forbidden();
            storeId = selected;
        }
        if (storeId.HasValue) await StoreScopeAsync(organizationId, storeId.Value, false, ct);
        return storeId;
    }

    private static Expression<Func<CheckoutDraft, bool>> SaleFilter(ReportScope scope) => x => x.OrganizationId == scope.OrganizationId &&
        (scope.StoreId == null || x.StoreId == scope.StoreId) && (scope.RegisterId == null || x.RegisterId == scope.RegisterId) &&
        (scope.CashierId == null || x.CashierId == scope.CashierId) && x.CompletedOn >= scope.From && x.CompletedOn < scope.To;

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static SalesReportRow ReportRow(string key, string label, string currency, SalesBucket? sale, RefundBucket? refund, int? activeMinutes)
    {
        var count = sale?.TransactionCount ?? 0;
        var total = sale?.TotalCents ?? 0;
        var lines = sale?.LineCount ?? 0;
        var costed = lines > 0 && sale!.UncostedLineCount == 0;
        var refunded = refund?.AmountCents ?? 0;
        return new(key, label, currency, count, total, sale?.SubtotalCents ?? 0, sale?.TaxCents ?? 0, sale?.CashCents ?? 0, sale?.CardCents ?? 0, count == 0 ? 0 : total / count,
            sale == null ? 0 : sale.DiscountCents, sale == null ? 0 : sale.DiscountedSalesCount,
            costed ? sale!.CostCents : null, costed ? checked(sale!.SubtotalCents - sale.CostCents) : null,
            lines == 0 ? null : (int)((long)(lines - sale!.UncostedLineCount) * 10_000 / lines),
            refunded, refund?.RefundCount ?? 0, refund?.VoidCount ?? 0, checked(total - refunded),
            sale is { TimedSalesCount: > 0 } ? (int)(sale.CheckoutSecondsTotal / sale.TimedSalesCount) : null, activeMinutes,
            sale?.SplitTenderCount ?? 0, sale?.SplitTenderCents ?? 0, sale?.UntenderedCount ?? 0, sale?.UntenderedCents ?? 0, sale?.UnitCount ?? 0);
    }
}
