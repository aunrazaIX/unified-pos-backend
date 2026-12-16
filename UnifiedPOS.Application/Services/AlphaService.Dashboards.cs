using System.Globalization;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.DTOs;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private const int TopCategoryCount = 5;
    private const int MaximumStoreRanking = 50;
    private const int TopCustomerCount = 10;
    private const int MaximumTargets = 500;
    private const int MaximumExceptionsPerKind = 100;
    private const int MaximumHealthRegisters = 100;
    private const int MaximumManualDiscounts = 200;
    private const string LinearRunRate = "linear-run-rate";
    private const string NotIntegrated = "not-integrated";

    public async Task<ResponseMessage> ActivityDashboardAsync(ActivityQuery query, CancellationToken ct)
    {
        await ActorAsync(ct);
        if (!Platform) throw PosException.Forbidden();
        if (query.OrganizationId.HasValue) await OrganizationScopeAsync(query.OrganizationId.Value, ct);
        if (query.StoreId.HasValue)
        {
            var store = await Repository.FindAsync<Location>(x => x.Id == query.StoreId.Value, ct) ?? throw PosException.Missing();
            if (query.OrganizationId.HasValue && store.OrganizationId != query.OrganizationId.Value) throw PosException.Missing();
        }
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var start = query.Period switch
        {
            "today" => today,
            "week" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            "month" => new DateOnly(today.Year, today.Month, 1),
            "year" => new DateOnly(today.Year, 1, 1),
            _ => throw PosException.Invalid("period must be today, week, month or year.")
        };
        var from = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var (previousFrom, previousTo) = query.Period == "today" ? (from.AddDays(-7), now.AddDays(-7)) : (from - (now - from), from);
        var current = new ReportScope(query.OrganizationId ?? Guid.Empty, query.StoreId, null, null, from, now, true);
        var previous = new ReportScope(query.OrganizationId ?? Guid.Empty, query.StoreId, null, null, previousFrom, previousTo, true);
        var sales = await Repository.SalesBucketsAsync(current, "slot", ct);
        var refunds = await Repository.RefundBucketsAsync(current, "slot", ct);
        var oldSales = await Repository.SalesBucketsAsync(previous, "slot", ct);
        var oldRefunds = await Repository.RefundBucketsAsync(previous, "slot", ct);
        var categories = await Repository.SalesBucketsAsync(current, "category", ct);
        var oldCategories = await Repository.SalesBucketsAsync(previous, "category", ct);
        var stores = await Repository.SalesBucketsAsync(current, "store", ct);
        var storeRefunds = await Repository.RefundBucketsAsync(current, "store", ct);
        var oldStores = await Repository.SalesBucketsAsync(previous, "store", ct);
        var oldStoreRefunds = await Repository.RefundBucketsAsync(previous, "store", ct);
        var categoryNames = await Repository.NamesAsync("category", categories.Select(x => Guid.Parse(x.Key)).Distinct().ToArray(), ct);
        var storeNames = await Repository.NamesAsync("store", stores.Select(x => Guid.Parse(x.Key)).Distinct().ToArray(), ct);
        var keys = SeriesBuckets(query.Period, start, today);
        var currencies = sales.Select(x => x.Currency).Concat(refunds.Select(x => x.Currency)).Concat(oldSales.Select(x => x.Currency))
            .Concat(oldRefunds.Select(x => x.Currency)).Concat(query.Currency == null ? [] : [query.Currency])
            .Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal);
        var views = currencies.Where(c => query.Currency == null || c == query.Currency).Select(currency =>
        {
            var s = sales.Where(x => x.Currency == currency).ToArray();
            var r = refunds.Where(x => x.Currency == currency).ToArray();
            var ps = oldSales.Where(x => x.Currency == currency).ToArray();
            var pr = oldRefunds.Where(x => x.Currency == currency).ToArray();
            var gross = s.Sum(x => x.TotalCents); var oldGross = ps.Sum(x => x.TotalCents);
            var count = s.Sum(x => x.TransactionCount); var oldCount = ps.Sum(x => x.TransactionCount);
            var refund = r.Sum(x => x.AmountCents); var oldRefund = pr.Sum(x => x.AmountCents);
            var currentSeries = FoldSeries(s, r, x => SeriesIndex(query.Period, start, DateOnly.FromDateTime(LocalTime(x, TimeZoneInfo.Utc)), LocalTime(x, TimeZoneInfo.Utc).Hour), keys.Length);
            var previousStart = DateOnly.FromDateTime(previousFrom);
            var previousSeries = FoldSeries(ps, pr, x => SeriesIndex(query.Period, previousStart, DateOnly.FromDateTime(LocalTime(x, TimeZoneInfo.Utc)), LocalTime(x, TimeZoneInfo.Utc).Hour), keys.Length);
            var categoryRows = categories.Where(x => x.Currency == currency && x.TotalCents > 0).GroupBy(x => x.Key)
                .Select(x => new { Key = x.Key, TotalCents = x.Sum(y => y.TotalCents) })
                .OrderByDescending(x => x.TotalCents).ToArray();
            var categoryTotal = categoryRows.Sum(x => x.TotalCents);
            var categoryViews = categoryRows.Take(TopCategoryCount).Select(x => new CategoryShare(Guid.Parse(x.Key), categoryNames.GetValueOrDefault(Guid.Parse(x.Key), x.Key), x.TotalCents,
                categoryTotal == 0 ? 0 : (int)(x.TotalCents * 10_000 / categoryTotal))).ToList();
            var other = categoryRows.Skip(TopCategoryCount).Sum(x => x.TotalCents);
            if (other > 0) categoryViews.Add(new CategoryShare(null, "Other", other, (int)(other * 10_000 / categoryTotal)));
            var categoryGrowth = WithCategoryGrowth(categoryViews, PreviousCategoryAmounts(oldCategories, currency));
            var refundByStore = storeRefunds.Where(x => x.Currency == currency).ToDictionary(x => x.Key, x => x.AmountCents);
            var oldRefundByStore = oldStoreRefunds.Where(x => x.Currency == currency).ToDictionary(x => x.Key, x => x.AmountCents);
            var oldNetByStore = oldStores.Where(x => x.Currency == currency).ToDictionary(x => x.Key, x => x.TotalCents - oldRefundByStore.GetValueOrDefault(x.Key));
            var ranking = stores.Where(x => x.Currency == currency).Select(x => new StoreRank(Guid.Parse(x.Key), storeNames.GetValueOrDefault(Guid.Parse(x.Key), x.Key),
                x.TotalCents - refundByStore.GetValueOrDefault(x.Key), x.TransactionCount, x.TransactionCount == 0 ? 0 : x.TotalCents / x.TransactionCount,
                Compare(x.TotalCents - refundByStore.GetValueOrDefault(x.Key), oldNetByStore.GetValueOrDefault(x.Key)).ChangeBasisPoints))
                .OrderByDescending(x => x.NetSalesCents).ThenBy(x => x.Name, StringComparer.Ordinal).Take(MaximumStoreRanking).ToArray();
            return new ActivityCurrencyView(currency, Compare(gross - refund, oldGross - oldRefund), Compare(refund, oldRefund), Compare(count, oldCount),
                Compare(count == 0 ? 0 : gross / count, oldCount == 0 ? 0 : oldGross / oldCount),
                keys.Select((key, i) => new SeriesPoint(key, currentSeries[i], previousSeries[i])).ToArray(), categoryGrowth, ranking, null, null);
        }).ToArray();
        return ResponseMessage.Ok(new ActivityDashboardView(query.Period, "UTC", query.OrganizationId, query.StoreId, from, now, previousFrom, previousTo, views, now));
    }

    public async Task<ResponseMessage> DiscountReportAsync(Guid organizationId, DashboardQuery query, CancellationToken ct)
    {
        var scope = await DashboardScopeAsync(organizationId, query, ct);
        var rows = await Repository.DiscountUsageAsync(scope, ct);
        var totals = rows.GroupBy(x => x.Currency).Select(g => new CurrencyDiscountTotal(g.Key, g.Sum(x => x.Uses), g.Sum(x => x.AmountCents))).ToArray();
        return ResponseMessage.Ok(new DiscountReportView(organizationId, scope.From, scope.To, scope.StoreId, [.. rows], totals, await Repository.ManualApprovalsAsync(scope, ct)));
    }

    public async Task<ResponseMessage> CustomerReportAsync(Guid organizationId, DashboardQuery query, CancellationToken ct)
    {
        var scope = await DashboardScopeAsync(organizationId, query, ct);
        var stats = await Repository.CustomerStatsAsync(scope, null, ct);
        var top = new List<TopCustomer>();
        foreach (var currency in await Repository.SaleCurrenciesAsync(scope, ct)) top.AddRange(await Repository.TopCustomersAsync(scope, currency, TopCustomerCount, ct));
        // Only the snapshot name and id leave the server; contact details are never part of a report.
        return ResponseMessage.Ok(new CustomerReportView(scope.From, scope.To, scope.StoreId, stats.Identified, stats.Anonymous, stats.New, stats.Customers - stats.New, [.. top]));
    }

    public async Task<ResponseMessage> TargetsAsync(Guid organizationId, TargetQuery query, CancellationToken ct)
    {
        var pinned = await ReportStoreAsync(organizationId, query.StoreId, ct);
        var storeOnly = pinned.HasValue && request.Role == UserRole.Manager;
        var rows = await Repository.ListAsync<RevenueTarget, TargetView>(x => x.OrganizationId == organizationId &&
                (query.Period == null || x.Period == query.Period) && (query.PeriodStart == null || x.PeriodStart == query.PeriodStart) &&
                (query.Currency == null || x.Currency == query.Currency) && (storeOnly || query.StoreId.HasValue ? x.StoreId == pinned : true),
            x => new TargetView(x.Id, x.OrganizationId, x.StoreId, x.Period, x.PeriodStart, x.Currency, x.TargetCents, x.Revision, x.ModifiedOn), MaximumTargets, ct);
        return ResponseMessage.Ok(rows.OrderBy(x => x.PeriodStart).ThenBy(x => x.StoreId).ThenBy(x => x.Currency, StringComparer.Ordinal).ToArray());
    }

    public async Task<ResponseMessage> SaveTargetAsync(Guid organizationId, TargetInput model, string key, CancellationToken ct)
    {
        await TargetWriterAsync(organizationId, model, ct);
        return await MutateAsync("Alpha.Target.Save", key, new { organizationId, model }, async () =>
        {
            await TargetWriterAsync(organizationId, model, ct);
            var start = model.PeriodStart!.Value;
            var row = await Repository.FindAsync<RevenueTarget>(x => x.OrganizationId == organizationId && x.StoreId == model.StoreId && x.Period == model.Period &&
                x.PeriodStart == start && x.Currency == model.Currency, ct);
            if (model.ExpectedRevision != (row?.Revision ?? 0)) throw PosException.Conflict("Target revision changed. Reload before saving.");
            if (row == null)
            {
                row = new RevenueTarget { OrganizationId = organizationId, StoreId = model.StoreId, Period = model.Period, PeriodStart = start, Currency = model.Currency, TargetCents = model.TargetCents };
                Repository.Add(row);
            }
            else
            {
                row.TargetCents = model.TargetCents;
                row.Revision++;
                row.ModifiedOn = DateTime.UtcNow;
            }
            AuditOrganization(organizationId, "Alpha.Target.Saved", row.Id, model.StoreId);
            return new TargetView(row.Id, organizationId, row.StoreId, row.Period, row.PeriodStart, row.Currency, row.TargetCents, row.Revision, row.ModifiedOn);
        }, ct);
    }

    // Projection is a linear run rate: net sales so far divided by the elapsed share of the period.
    public async Task<ResponseMessage> TargetProgressAsync(Guid organizationId, TargetQuery query, CancellationToken ct)
    {
        var storeId = await ReportStoreAsync(organizationId, query.StoreId, ct);
        var currency = query.Currency ?? await OrganizationCurrencyAsync(organizationId, ct);
        var period = query.Period ?? "month";
        var zone = await ZoneAsync(storeId, ct);
        var now = DateTime.UtcNow;
        var start = query.PeriodStart ?? PeriodStartOf(period, DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone)));
        ValidatePeriodStart(period, start);
        var from = LocalMidnightUtc(start, zone);
        var to = LocalMidnightUtc(period == "month" ? start.AddMonths(1) : start.AddYears(1), zone);
        var until = now < from ? from : now > to ? to : now;
        var actual = until > from ? await NetSalesAsync(new ReportScope(organizationId, storeId, null, null, from, until), currency, ct) : 0;
        var elapsed = (int)((until - from).Ticks * 10_000 / (to - from).Ticks);
        var projected = elapsed == 0 ? 0 : elapsed == 10_000 ? actual : checked(actual * 10_000 / elapsed);
        var target = await Repository.FindAsync<RevenueTarget>(x => x.OrganizationId == organizationId && x.StoreId == storeId && x.Period == period && x.PeriodStart == start && x.Currency == currency, ct);
        int? Attainment(long value) => target == null ? null : (int)Math.Min(int.MaxValue, value * 10_000 / target.TargetCents);
        return ResponseMessage.Ok(new TargetProgressView(period, start, from, to, zone.Id, storeId, currency, actual, target?.TargetCents, projected, elapsed,
            Attainment(actual), Attainment(projected), LinearRunRate));
    }

    // Current period runs from its local start to now; the previous period is the same length immediately before it,
    // except "today", which compares with the same weekday one week earlier up to the same time of day.
    public async Task<ResponseMessage> OverviewAsync(Guid organizationId, OverviewQuery query, CancellationToken ct)
    {
        var storeId = await ReportStoreAsync(organizationId, query.StoreId, ct);
        var currency = query.Currency ?? await OrganizationCurrencyAsync(organizationId, ct);
        var zone = await ZoneAsync(storeId, ct);
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
        var startDate = query.Period switch
        {
            "today" => today,
            "week" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            "month" => new DateOnly(today.Year, today.Month, 1),
            "year" => new DateOnly(today.Year, 1, 1),
            _ => throw PosException.Invalid("period must be today, week, month or year.")
        };
        var from = LocalMidnightUtc(startDate, zone);
        var to = now > from ? now : from.AddTicks(1);
        var (previousFrom, previousTo) = query.Period == "today" ? (from.AddDays(-7), to.AddDays(-7)) : (from - (to - from), from);
        var current = new ReportScope(organizationId, storeId, null, null, from, to);
        var previous = new ReportScope(organizationId, storeId, null, null, previousFrom, previousTo);

        var currentSlots = (await Repository.SalesBucketsAsync(current, "slot", ct)).Where(x => x.Currency == currency).ToArray();
        var previousSlots = (await Repository.SalesBucketsAsync(previous, "slot", ct)).Where(x => x.Currency == currency).ToArray();
        var currentRefunds = (await Repository.RefundBucketsAsync(current, "slot", ct)).Where(x => x.Currency == currency).ToArray();
        var previousRefunds = (await Repository.RefundBucketsAsync(previous, "slot", ct)).Where(x => x.Currency == currency).ToArray();

        var (sales, count) = (currentSlots.Sum(x => x.TotalCents), currentSlots.Sum(x => x.TransactionCount));
        var (oldSales, oldCount) = (previousSlots.Sum(x => x.TotalCents), previousSlots.Sum(x => x.TransactionCount));
        var net = sales - currentRefunds.Sum(x => x.AmountCents);
        var oldNet = oldSales - previousRefunds.Sum(x => x.AmountCents);
        var basket = count == 0 ? 0 : sales / count;
        var oldBasket = oldCount == 0 ? 0 : oldSales / oldCount;

        var hourly = new long[24];
        foreach (var slot in currentSlots) hourly[LocalTime(slot.Key, zone).Hour] += slot.TotalCents;
        foreach (var refund in currentRefunds) hourly[LocalTime(refund.Key, zone).Hour] -= refund.AmountCents;

        var series = SeriesBuckets(query.Period, startDate, today);
        var currentSeries = FoldSeries(currentSlots, currentRefunds, x => SeriesIndex(query.Period, startDate, DateOnly.FromDateTime(LocalTime(x, zone)), LocalTime(x, zone).Hour), series.Length);
        var previousStart = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(previousFrom, zone));
        var previousSeries = FoldSeries(previousSlots, previousRefunds, x => SeriesIndex(query.Period, previousStart, DateOnly.FromDateTime(LocalTime(x, zone)), LocalTime(x, zone).Hour), series.Length);

        return ResponseMessage.Ok(new OverviewView(query.Period, currency, zone.Id, storeId, from, to, previousFrom, previousTo,
            Compare(net, oldNet), Compare(count, oldCount), Compare(basket, oldBasket),
            series.Select((key, i) => new SeriesPoint(key, currentSeries[i], previousSeries[i])).ToArray(), hourly,
            await CategorySharesAsync(current, previous, currency, ct), storeId.HasValue && request.Role == UserRole.Manager ? [] : await StoreRankingAsync(current, previous, currency, ct),
            DateTime.UtcNow));
    }

    public async Task<ResponseMessage> ExceptionsAsync(Guid organizationId, ExceptionQuery query, CancellationToken ct)
    {
        var storeId = await ReportStoreAsync(organizationId, query.StoreId, ct);
        var now = DateTime.UtcNow;
        var since = now.AddDays(-query.Days);
        var items = new List<ExceptionItem>();
        items.AddRange(await Repository.ListAsync<DiscountApproval, ExceptionItem>(x => x.OrganizationId == organizationId && (storeId == null || x.StoreId == storeId) &&
                x.UsedOn == null && x.ExpiresOn > now,
            x => new ExceptionItem("discount-approval", x.Id, "Manual discount approval pending", "Approved up to " + x.MaxBasisPoints + " basis points; not yet used.",
                x.StoreId, null, null, x.CreatedOn, x.DraftId), MaximumExceptionsPerKind, ct));
        items.AddRange(await Repository.ListAsync<AlphaRefund, ExceptionItem>(x => x.OrganizationId == organizationId && (storeId == null || x.StoreId == storeId) && x.CreatedOn >= since,
            x => new ExceptionItem(x.Kind, x.Id, x.Kind == VoidKind ? "Sale voided" : "Sale refunded", "Receipt " + x.ReceiptNumber + " by " + x.Method,
                x.StoreId, x.AmountCents, x.Currency, x.CreatedOn, x.SaleId), MaximumExceptionsPerKind, ct));
        items.AddRange(await Repository.ListAsync<StockMovement, ExceptionItem>(x => x.OrganizationId == organizationId && (storeId == null || x.StoreId == storeId) && x.CreatedOn >= since &&
                x.DraftId == null,
            x => new ExceptionItem("stock-adjustment", x.Id, "Manual stock adjustment", "Reason: " + x.Reason,
                x.StoreId, null, null, x.CreatedOn, x.ProductId), MaximumExceptionsPerKind, ct));
        items.AddRange(await Repository.ListAsync<CashShift, ExceptionItem>(x => x.OrganizationId == organizationId && (storeId == null || x.StoreId == storeId) &&
                x.ClosedOn >= since && x.VarianceCents != null && x.VarianceCents != 0,
            x => new ExceptionItem("cash-variance", x.Id, "Cash variance at shift close", "Counted cash differs from expected cash.",
                x.StoreId, x.VarianceCents, x.Currency, x.ClosedOn!.Value, x.RegisterId), MaximumExceptionsPerKind, ct));
        var stale = now - StaleShiftAge;
        items.AddRange(await Repository.ListAsync<CashShift, ExceptionItem>(x => x.OrganizationId == organizationId && (storeId == null || x.StoreId == storeId) &&
                x.ClosedOn == null && x.CreatedOn < stale,
            x => new ExceptionItem("day-close", x.Id, "Shift still open", "Shift opened more than 24 hours ago is not closed.",
                x.StoreId, null, x.Currency, x.CreatedOn, x.RegisterId), MaximumExceptionsPerKind, ct));
        return ResponseMessage.Ok(items.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToArray());
    }

    public async Task<ResponseMessage> StoreHealthAsync(Guid storeId, CancellationToken ct)
    {
        await ActorAsync(ct);
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        if (request.Role == UserRole.Manager && await SelectedStoreAsync(ct) != storeId) throw PosException.Forbidden();
        var onlineSince = DateTime.UtcNow - RegisterOnlineWindow;
        var registers = await Repository.ListAsync<Register, RegisterHealth>(x => x.LocationId == storeId,
            x => new RegisterHealth(x.Id, x.Name, x.IsActive, x.IsActive && x.LastSeenAt >= onlineSince, x.LastSeenAt, x.ReceiptPrinter, x.Scanner, x.CardTerminalLabel), MaximumHealthRegisters, ct);
        return ResponseMessage.Ok(new StoreHealthView(storeId, DateTime.UtcNow, await Repository.LastSaleAtAsync(storeId, ct),
            await Repository.CountAsync<CashShift>(x => x.StoreId == storeId && x.ClosedOn == null, ct),
            registers.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray(), [new IntegrationStatus("thrive-catalog-sync", NotIntegrated)]));
    }

    // Lists what the register's store can apply by hand right now, in the organization currency; checkout re-validates on quote.
    public async Task<ResponseMessage> ManualDiscountsAsync(Guid registerId, CancellationToken ct)
    {
        var actor = await ActorAsync(ct);
        Location store;
        if (actor.Role == UserRole.Cashier) store = (await CashierRegisterAsync(registerId, ct)).Store;
        else
        {
            if (actor.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
            var register = await Repository.FindAsync<Register>(x => x.Id == registerId && x.IsActive, ct) ?? throw PosException.Missing();
            store = await StoreScopeAsync(OrgId, register.LocationId, false, ct);
            if (actor.Role == UserRole.Manager && await SelectedStoreAsync(ct) != store.Id) throw PosException.Forbidden();
        }
        var currency = await OrganizationCurrencyAsync(store.OrganizationId, ct);
        var rows = await Repository.ListAsync<DiscountConfiguration, DiscountConfiguration>(x => x.OrganizationId == store.OrganizationId && x.State == DiscountEngine.ActiveState &&
            x.Currency == currency, x => x, MaximumActiveDiscounts, ct);
        var now = DateTimeOffset.UtcNow;
        return ResponseMessage.Ok(rows.Select(row => (Row: row, Value: ReadDiscountConfiguration(row.ConfigurationJson)))
            .Where(c => c.Value.Application.Method == "manual" && DiscountEngine.UnsupportedFeatures(c.Value).Count == 0 && DiscountEngine.IsAvailable(c.Value, store.Id, now))
            .OrderBy(c => c.Row.Name, StringComparer.Ordinal).Take(MaximumManualDiscounts)
            .Select(c => new ManualDiscountOption(c.Row.Id, c.Row.Name, c.Row.Revision, c.Row.Type,
                (c.Value.Benefit as DiscountDTO.Percentage)?.BasisPoints ?? (c.Value.Benefit as DiscountDTO.Threshold)?.BasisPoints,
                (c.Value.Benefit as DiscountDTO.FixedItem)?.AmountMinor ?? (c.Value.Benefit as DiscountDTO.FixedCart)?.AmountMinor, c.Row.Currency))
            .ToArray());
    }

    private static readonly TimeSpan StaleShiftAge = TimeSpan.FromHours(24);

    private Task<ReportScope> DashboardScopeAsync(Guid organizationId, DashboardQuery query, CancellationToken ct) =>
        ReportScopeAsync(organizationId, new ReportQuery { From = query.From, To = query.To, StoreId = query.StoreId }, ct);

    private async Task TargetWriterAsync(Guid organizationId, TargetInput model, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (!OrganizationAdmin) throw PosException.Forbidden();
        if (model.PeriodStart is not DateOnly start) throw PosException.Invalid("periodStart is required.");
        ValidatePeriodStart(model.Period, start);
        if (model.StoreId.HasValue) await StoreScopeAsync(organizationId, model.StoreId.Value, true, ct);
    }

    private static void ValidatePeriodStart(string period, DateOnly start)
    {
        if (start.Day != 1 || (period == "year" && start.Month != 1)) throw PosException.Invalid("periodStart must be the first day of the month or year.");
    }

    private static DateOnly PeriodStartOf(string period, DateOnly date) => period == "year" ? new DateOnly(date.Year, 1, 1) : new DateOnly(date.Year, date.Month, 1);

    private async Task<string> OrganizationCurrencyAsync(Guid organizationId, CancellationToken ct) =>
        (await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing()).Currency;

    private async Task<TimeZoneInfo> ZoneAsync(Guid? storeId, CancellationToken ct) =>
        await ReportZoneAsync(new ReportScope(Guid.Empty, storeId, null, null, default, default), ct);

    private async Task<long> NetSalesAsync(ReportScope scope, string currency, CancellationToken ct)
    {
        var sales = (await Repository.SalesBucketsAsync(scope, "total", ct)).Where(x => x.Currency == currency).Sum(x => x.TotalCents);
        var refunds = (await Repository.RefundBucketsAsync(scope, "total", ct)).Where(x => x.Currency == currency).Sum(x => x.AmountCents);
        return checked(sales - refunds);
    }

    private static Comparison Compare(long current, long previous) =>
        new(current, previous, previous == 0 ? null : (int)Math.Clamp((current - previous) * 10_000 / Math.Abs(previous), int.MinValue, int.MaxValue));

    private static DateTime LocalTime(string slotKey, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.Parse(slotKey, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal), zone);

    // today: 24 local hours; week: 7 days; month: days of the month; year: 12 months.
    private static string[] SeriesBuckets(string period, DateOnly start, DateOnly today) => period switch
    {
        "today" => Enumerable.Range(0, 24).Select(h => $"{h:00}:00").ToArray(),
        "week" => Enumerable.Range(0, 7).Select(d => start.AddDays(d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray(),
        "month" => Enumerable.Range(0, DateTime.DaysInMonth(today.Year, today.Month)).Select(d => start.AddDays(d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray(),
        _ => Enumerable.Range(0, 12).Select(m => start.AddMonths(m).ToString("yyyy-MM", CultureInfo.InvariantCulture)).ToArray()
    };

    private static int SeriesIndex(string period, DateOnly start, DateOnly date, int hour) => period switch
    {
        "today" => hour,
        "year" => (date.Year - start.Year) * 12 + date.Month - start.Month,
        _ => date.DayNumber - start.DayNumber
    };

    private static long[] FoldSeries(SalesBucket[] sales, RefundBucket[] refunds, Func<string, int> index, int length)
    {
        var values = new long[length];
        foreach (var x in sales) { var i = index(x.Key); if (i >= 0 && i < length) values[i] += x.TotalCents; }
        foreach (var x in refunds) { var i = index(x.Key); if (i >= 0 && i < length) values[i] -= x.AmountCents; }
        return values;
    }

    // Previous-period gross per category key; selection stays on the current period, and "Other" gets whatever the listed categories leave.
    private static Dictionary<string, long> PreviousCategoryAmounts(IEnumerable<SalesBucket> previous, string currency) =>
        previous.Where(x => x.Currency == currency && x.TotalCents > 0).GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.Sum(y => y.TotalCents));

    private static CategoryShare[] WithCategoryGrowth(IEnumerable<CategoryShare> shares, IReadOnlyDictionary<string, long> previous)
    {
        var items = shares.ToArray();
        var named = items.Where(x => x.CategoryId.HasValue).Sum(x => previous.GetValueOrDefault(x.CategoryId!.Value.ToString()));
        var other = previous.Values.Sum() - named;
        return items.Select(x =>
        {
            var before = x.CategoryId is Guid id ? previous.GetValueOrDefault(id.ToString()) : other;
            return x with { PreviousAmountCents = before, ChangeBasisPoints = Compare(x.AmountCents, before).ChangeBasisPoints };
        }).ToArray();
    }

    private async Task<CategoryShare[]> CategorySharesAsync(ReportScope scope, ReportScope previousScope, string currency, CancellationToken ct)
    {
        var rows = (await Repository.SalesBucketsAsync(scope, "category", ct)).Where(x => x.Currency == currency && x.TotalCents > 0)
            .OrderByDescending(x => x.TotalCents).ThenBy(x => x.Key, StringComparer.Ordinal).ToArray();
        var total = rows.Sum(x => x.TotalCents);
        if (total == 0) return [];
        var names = await Repository.NamesAsync("category", rows.Take(TopCategoryCount).Select(x => Guid.Parse(x.Key)).ToArray(), ct);
        int Share(long amount) => (int)(amount * 10_000 / total);
        var shares = rows.Take(TopCategoryCount).Select(x => new CategoryShare(Guid.Parse(x.Key), names.GetValueOrDefault(Guid.Parse(x.Key), x.Key), x.TotalCents, Share(x.TotalCents))).ToList();
        var other = rows.Skip(TopCategoryCount).Sum(x => x.TotalCents);
        if (other > 0) shares.Add(new CategoryShare(null, "Other", other, Share(other)));
        return WithCategoryGrowth(shares, PreviousCategoryAmounts(await Repository.SalesBucketsAsync(previousScope, "category", ct), currency));
    }

    private async Task<StoreRank[]> StoreRankingAsync(ReportScope current, ReportScope previous, string currency, CancellationToken ct)
    {
        async Task<Dictionary<string, (long Net, int Count, long Sales)>> NetByStore(ReportScope scope)
        {
            var refunds = (await Repository.RefundBucketsAsync(scope, "store", ct)).Where(x => x.Currency == currency).ToDictionary(x => x.Key, x => x.AmountCents);
            return (await Repository.SalesBucketsAsync(scope, "store", ct)).Where(x => x.Currency == currency)
                .ToDictionary(x => x.Key, x => (x.TotalCents - refunds.GetValueOrDefault(x.Key), x.TransactionCount, x.TotalCents));
        }
        var now = await NetByStore(current);
        var before = await NetByStore(previous);
        var names = await Repository.NamesAsync("store", now.Keys.Select(Guid.Parse).ToArray(), ct);
        return now.Select(x => new StoreRank(Guid.Parse(x.Key), names.GetValueOrDefault(Guid.Parse(x.Key), x.Key), x.Value.Net, x.Value.Count,
                x.Value.Count == 0 ? 0 : x.Value.Sales / x.Value.Count, Compare(x.Value.Net, before.GetValueOrDefault(x.Key).Net).ChangeBasisPoints))
            .OrderByDescending(x => x.NetSalesCents).ThenBy(x => x.Name, StringComparer.Ordinal).Take(MaximumStoreRanking).ToArray();
    }
}
