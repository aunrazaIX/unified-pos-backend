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

    public async Task<ResponseMessage> SalesReportAsync(Guid organizationId, ReportQuery query, CancellationToken ct) =>
        ResponseMessage.Ok(await BuildSalesReportAsync(organizationId, query, ct));

    public async Task<ResponseMessage> TopProductsAsync(Guid organizationId, ReportQuery query, CancellationToken ct) =>
        ResponseMessage.Ok(await BuildTopProductsAsync(organizationId, query, ct));

    public async Task<CsvFile> ExportSalesReportAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        var report = await BuildSalesReportAsync(organizationId, query, ct);
        var content = CsvExport.Build(["groupBy", "key", "label", "currency", "transactionCount", "totalCents", "subtotalCents", "taxCents", "cashCents", "cardCents", "averageBasketCents"],
            report.Rows.Select(x => (IReadOnlyList<object?>)[report.GroupBy, x.Key, x.Label, x.Currency, x.TransactionCount, x.TotalCents, x.SubtotalCents, x.TaxCents, x.CashCents, x.CardCents, x.AverageBasketCents]));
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

    private async Task<SalesReportView> BuildSalesReportAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        if (!ReportGroups.Contains(query.GroupBy)) throw PosException.Invalid("groupBy must be day, hour, store, register, cashier or category.");
        var (filter, from, to) = await ReportFilterAsync(organizationId, query, ct);
        var buckets = await Repository.SalesBucketsAsync(filter, query.GroupBy, ct);
        var labels = query.GroupBy is "day" or "hour" ? [] : await Repository.NamesAsync(query.GroupBy, buckets.Select(x => Guid.Parse(x.Key)).Distinct().ToArray(), ct);
        var rows = buckets.OrderBy(x => x.Key, StringComparer.Ordinal).ThenBy(x => x.Currency, StringComparer.Ordinal)
            .Select(x => ReportRow(x.Key, labels.TryGetValue(Guid.TryParse(x.Key, out var id) ? id : Guid.Empty, out var label) ? label : x.Key, x)).ToArray();
        var totals = (await Repository.CompletedTotalsAsync(filter, ct)).Select(x => ReportRow("total", "Total", new SalesBucket(x.Currency, "total", x.SalesCount, x.TotalCents,
            checked(x.TotalCents - x.TaxCents), x.TaxCents, x.CashCents, x.CardCents))).ToArray();
        return new SalesReportView(organizationId, from, to, query.GroupBy, rows, totals);
    }

    private async Task<TopProductsView> BuildTopProductsAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        if (query.Limit is < 1 or > 50) throw PosException.Invalid("limit must be 1–50.");
        var (filter, from, to) = await ReportFilterAsync(organizationId, query, ct);
        return new TopProductsView(organizationId, from, to, (await Repository.TopProductsAsync(filter, query.Limit, ct)).ToArray());
    }

    // Owner/Admin and Platform report on the organization; a Manager is pinned to the selected store; Cashiers have no reports.
    private async Task<(Expression<Func<CheckoutDraft, bool>> Filter, DateTime From, DateTime To)> ReportFilterAsync(Guid organizationId, ReportQuery query, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        var storeId = query.StoreId;
        if (request.Role == UserRole.Manager)
        {
            var selected = await SelectedStoreAsync(ct);
            if (storeId.HasValue && storeId != selected) throw PosException.Forbidden();
            storeId = selected;
        }
        if (storeId.HasValue) await StoreScopeAsync(organizationId, storeId.Value, false, ct);
        if (query.From is not DateTime fromValue || query.To is not DateTime toValue) throw PosException.Invalid("from and to are required ISO-8601 instants.");
        var from = Utc(fromValue); var to = Utc(toValue);
        if (from >= to || to - from > TimeSpan.FromDays(MaximumReportDays)) throw PosException.Invalid("from must be before to, and the range at most 366 days.");
        var registerId = query.RegisterId; var cashierId = query.CashierId;
        return (x => x.OrganizationId == organizationId && (storeId == null || x.StoreId == storeId) && (registerId == null || x.RegisterId == registerId) &&
            (cashierId == null || x.CashierId == cashierId) && x.CompletedOn >= from && x.CompletedOn < to, from, to);
    }

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static SalesReportRow ReportRow(string key, string label, SalesBucket x) => new(key, label, x.Currency, x.TransactionCount, x.TotalCents, x.SubtotalCents, x.TaxCents,
        x.CashCents, x.CardCents, x.TransactionCount == 0 ? 0 : x.TotalCents / x.TransactionCount);
}
