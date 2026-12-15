using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    // Actor names are resolved in the same query; operation payloads and credentials are never part of an audit event.
    public Task<DataListResponse<AuditEventView>> AuditEventsAsync(Expression<Func<AuditEvent, bool>> filter, Pagination page, CancellationToken ct) =>
        RepositoryQuery.PageAsync(context.Set<AuditEvent>(), filter, x => new AuditEventView(x.Id, x.Action, x.EntityId, x.LocationId, x.ActorId,
            context.Set<User>().Where(u => u.Id == x.ActorId).Select(u => u.DisplayName == "" ? u.UserName : u.DisplayName).FirstOrDefault() ?? "", x.Reason, x.CreatedOn), page, ct);

    public Task<List<T>> TrackedListAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity => context.Set<T>().Where(filter).ToListAsync(ct);

    // Every sellable organization product, left-joined to this store's stock row; products without a row are "untracked".
    public async Task<DataListResponse<StockView>> StockAsync(Guid organizationId, Guid storeId, string? search, bool lowStockOnly, Pagination page, CancellationToken ct)
    {
        var products = context.Set<Product>().AsNoTracking().Where(p => p.OrganizationId == organizationId && p.MergedIntoId == null && p.MinimumAge == 0 &&
            (search == null || p.Name.Contains(search) || p.Sku.Contains(search) || p.Barcode == search));
        var rows = from p in products
                   join s in context.Set<StoreStock>().AsNoTracking().Where(s => s.LocationId == storeId) on p.Id equals s.ProductId into stock
                   from s in stock.DefaultIfEmpty()
                   select new { p.Id, p.Name, p.Sku, p.Barcode, OnHand = s == null ? (decimal?)null : s.Quantity, Reorder = s == null ? 0 : s.ReorderLevel, Updated = s == null ? (DateTime?)null : s.ModifiedOn };
        if (lowStockOnly) rows = rows.Where(x => x.OnHand != null && (x.OnHand <= 0 || x.OnHand <= x.Reorder));
        var count = await rows.CountAsync(ct);
        var items = await rows.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(items.Select(x => new StockView(x.Id, x.Name, x.Sku, x.Barcode, x.OnHand ?? 0, x.Reorder, StockRules.Status(x.OnHand, x.Reorder), x.Updated)).ToList(), count, page.CurrentPage, page.PageSize);
    }

    // Distinct sellable products that are low or out in the given store, or in any store of the organization.
    public async Task<StockCounts> StockCountsAsync(Guid organizationId, Guid? storeId, CancellationToken ct)
    {
        var rows = from s in context.Set<StoreStock>().AsNoTracking()
                   join p in context.Set<Product>().AsNoTracking() on s.ProductId equals p.Id
                   where p.OrganizationId == organizationId && p.MergedIntoId == null && p.MinimumAge == 0 && (storeId == null || s.LocationId == storeId)
                   select new { s.ProductId, s.Quantity, s.ReorderLevel };
        var outCount = await rows.Where(x => x.Quantity <= 0).Select(x => x.ProductId).Distinct().CountAsync(ct);
        var lowCount = await rows.Where(x => x.Quantity > 0 && x.Quantity <= x.ReorderLevel).Select(x => x.ProductId).Distinct().CountAsync(ct);
        return new(lowCount, outCount);
    }

    private IQueryable<CheckoutDraft> ScopedSales(ReportScope scope) => context.Set<CheckoutDraft>().AsNoTracking().Where(x =>
        x.OrganizationId == scope.OrganizationId && x.CompletedOn != null && x.DeletedOn == null && x.CompletedOn >= scope.From && x.CompletedOn < scope.To &&
        (scope.StoreId == null || x.StoreId == scope.StoreId) && (scope.RegisterId == null || x.RegisterId == scope.RegisterId) && (scope.CashierId == null || x.CashierId == scope.CashierId));

    private IQueryable<AlphaRefund> ScopedRefunds(ReportScope scope) => context.Set<AlphaRefund>().AsNoTracking().Where(x =>
        x.OrganizationId == scope.OrganizationId && x.CreatedOn >= scope.From && x.CreatedOn < scope.To &&
        (scope.StoreId == null || x.StoreId == scope.StoreId) && (scope.RegisterId == null || x.RegisterId == scope.RegisterId) && (scope.CashierId == null || x.SaleCashierId == scope.CashierId));

    private sealed class SaleAggregate
    {
        public string Currency { get; set; } = "";
        public Guid Id { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public int Day { get; set; }
        public int Hour { get; set; }
        public int Quarter { get; set; }
        public int Count { get; set; }
        public long Total { get; set; }
        public long Subtotal { get; set; }
        public long Tax { get; set; }
        public long Cash { get; set; }
        public long Card { get; set; }
        public long Discount { get; set; }
        public int Discounted { get; set; }
        public long Cost { get; set; }
        public int Lines { get; set; }
        public int Uncosted { get; set; }
        public long Seconds { get; set; }
        public int Timed { get; set; }
    }

    // Every grouping groups by plain columns or scalar expressions and projects into a member-initialized class, which SQL Server translates.
    public async Task<List<SalesBucket>> SalesBucketsAsync(ReportScope scope, string grouping, CancellationToken ct)
    {
        var sales = ScopedSales(scope);
        if (grouping == "category") return await CategoryBucketsAsync(sales, ct);
        var useSlot = grouping == "slot";
        var useId = grouping is "store" or "register" or "cashier";
        var keyed = sales.Select(x => new
        {
            x.Currency,
            // Non-entity groupings key on the organization column (constant within the scope) so every branch stays a uniqueidentifier.
            Id = grouping == "store" ? x.StoreId : grouping == "register" ? x.RegisterId : grouping == "cashier" ? x.CashierId : x.OrganizationId,
            Year = useSlot ? x.CompletedOn!.Value.Year : 0, Month = useSlot ? x.CompletedOn!.Value.Month : 0, Day = useSlot ? x.CompletedOn!.Value.Day : 0,
            Hour = useSlot ? x.CompletedOn!.Value.Hour : 0, Quarter = useSlot ? x.CompletedOn!.Value.Minute / 15 : 0,
            Sale = x
        });
        var rows = await keyed.GroupBy(x => new { x.Currency, x.Id, x.Year, x.Month, x.Day, x.Hour, x.Quarter }).Select(g => new SaleAggregate
        {
            Currency = g.Key.Currency, Id = g.Key.Id, Year = g.Key.Year, Month = g.Key.Month, Day = g.Key.Day, Hour = g.Key.Hour, Quarter = g.Key.Quarter, Count = g.Count(),
            Total = g.Sum(x => x.Sale.TotalCents), Subtotal = g.Sum(x => x.Sale.SubtotalCents), Tax = g.Sum(x => x.Sale.TaxAmountCents),
            Cash = g.Sum(x => x.Sale.PlannedCashCents), Card = g.Sum(x => x.Sale.PlannedCardCents),
            Discount = g.Sum(x => x.Sale.DiscountCents), Discounted = g.Count(x => x.Sale.DiscountCents > 0),
            Cost = g.Sum(x => x.Sale.CostCents), Lines = g.Sum(x => x.Sale.LineCount), Uncosted = g.Sum(x => x.Sale.UncostedLineCount),
            Seconds = g.Sum(x => (long)(x.Sale.CheckoutSeconds ?? 0)), Timed = g.Count(x => x.Sale.CheckoutSeconds != null)
        }).ToListAsync(ct);
        return rows.Select(x => new SalesBucket(x.Currency, useSlot ? SlotKey(x.Year, x.Month, x.Day, x.Hour, x.Quarter) : useId ? x.Id.ToString() : "total", x.Count, x.Total, x.Subtotal, x.Tax, x.Cash, x.Card,
            x.Discount, x.Discounted, x.Cost, x.Lines, x.Uncosted, x.Seconds, x.Timed)).ToList();
    }

    // Category rows carry pre-discount, pre-tax line amounts; tax, tenders and sale-level discounts are not allocated to lines.
    private async Task<List<SalesBucket>> CategoryBucketsAsync(IQueryable<CheckoutDraft> sales, CancellationToken ct)
    {
        var lines = from d in sales
                    join l in context.Set<CheckoutDraftLine>().AsNoTracking() on d.Id equals l.CheckoutDraftId
                    join p in context.Set<Product>().AsNoTracking() on l.ProductId equals p.Id
                    select new { SaleId = d.Id, d.Currency, p.CategoryId, Amount = l.UnitPriceCents * l.Quantity, Cost = (l.UnitCostCents ?? 0) * l.Quantity, Uncosted = l.UnitCostCents == null ? 1 : 0 };
        var rows = await lines.GroupBy(x => new { x.Currency, x.CategoryId }).Select(g => new SaleAggregate
        {
            Currency = g.Key.Currency, Id = g.Key.CategoryId, Count = g.Select(x => x.SaleId).Distinct().Count(), Total = g.Sum(x => x.Amount), Subtotal = g.Sum(x => x.Amount),
            Cost = g.Sum(x => x.Cost), Lines = g.Count(), Uncosted = g.Sum(x => x.Uncosted)
        }).ToListAsync(ct);
        return rows.Select(x => new SalesBucket(x.Currency, x.Id.ToString(), x.Count, x.Total, x.Subtotal, 0, 0, 0, null, null, x.Cost, x.Lines, x.Uncosted, 0, 0)).ToList();
    }

    private sealed class RefundAggregate
    {
        public string Currency { get; set; } = "";
        public Guid Id { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public int Day { get; set; }
        public int Hour { get; set; }
        public int Quarter { get; set; }
        public long Amount { get; set; }
        public int Refunds { get; set; }
        public int Voids { get; set; }
    }

    // Refunds and voids are reported when they happen, keyed like sales; cashier means the original sale's cashier.
    public async Task<List<RefundBucket>> RefundBucketsAsync(ReportScope scope, string grouping, CancellationToken ct)
    {
        var refunds = ScopedRefunds(scope);
        if (grouping == "category")
        {
            var lines = from r in refunds join l in context.Set<AlphaRefundLine>().AsNoTracking() on r.Id equals l.RefundId
                        select new { r.Id, r.Currency, l.CategoryId, l.AmountCents, r.Kind };
            var categories = await lines.GroupBy(x => new { x.Currency, x.CategoryId }).Select(g => new RefundAggregate
            {
                Currency = g.Key.Currency, Id = g.Key.CategoryId, Amount = g.Sum(x => x.AmountCents),
                Refunds = g.Where(x => x.Kind == "refund").Select(x => x.Id).Distinct().Count(), Voids = g.Where(x => x.Kind == "void").Select(x => x.Id).Distinct().Count()
            }).ToListAsync(ct);
            return categories.Select(x => new RefundBucket(x.Currency, x.Id.ToString(), x.Amount, x.Refunds, x.Voids)).ToList();
        }
        var useSlot = grouping == "slot";
        var useId = grouping is "store" or "register" or "cashier";
        var rows = await refunds.Select(x => new
        {
            x.Currency,
            Id = grouping == "store" ? x.StoreId : grouping == "register" ? x.RegisterId : grouping == "cashier" ? x.SaleCashierId : x.OrganizationId,
            Year = useSlot ? x.CreatedOn.Year : 0, Month = useSlot ? x.CreatedOn.Month : 0, Day = useSlot ? x.CreatedOn.Day : 0,
            Hour = useSlot ? x.CreatedOn.Hour : 0, Quarter = useSlot ? x.CreatedOn.Minute / 15 : 0,
            x.AmountCents, x.Kind
        }).GroupBy(x => new { x.Currency, x.Id, x.Year, x.Month, x.Day, x.Hour, x.Quarter }).Select(g => new RefundAggregate
        {
            Currency = g.Key.Currency, Id = g.Key.Id, Year = g.Key.Year, Month = g.Key.Month, Day = g.Key.Day, Hour = g.Key.Hour, Quarter = g.Key.Quarter, Amount = g.Sum(x => x.AmountCents),
            Refunds = g.Count(x => x.Kind == "refund"), Voids = g.Count(x => x.Kind == "void")
        }).ToListAsync(ct);
        return rows.Select(x => new RefundBucket(x.Currency, useSlot ? SlotKey(x.Year, x.Month, x.Day, x.Hour, x.Quarter) : useId ? x.Id.ToString() : "total", x.Amount, x.Refunds, x.Voids)).ToList();
    }

    public Task<List<OnlineSpan>> OnlineSpansAsync(ReportScope scope, int limit, CancellationToken ct) =>
        (from i in context.Set<RegisterOnlineInterval>().AsNoTracking()
         join s in context.Set<Location>().AsNoTracking() on i.StoreId equals s.Id
         where s.OrganizationId == scope.OrganizationId && i.LastSeenOn >= scope.From && i.StartedOn < scope.To &&
               (scope.StoreId == null || i.StoreId == scope.StoreId) && (scope.RegisterId == null || i.RegisterId == scope.RegisterId)
         orderby i.StartedOn, i.Id
         select new OnlineSpan(i.RegisterId, i.StartedOn, i.LastSeenOn)).Take(limit).ToListAsync(ct);

    private static string SlotKey(int year, int month, int day, int hour, int quarter) =>
        new DateTime(year, month, day, hour, quarter * 15, 0, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);

    public async Task<List<TopProductRow>> TopProductsAsync(Expression<Func<CheckoutDraft, bool>> filter, int limit, CancellationToken ct) =>
        (await (from d in context.Set<CheckoutDraft>().AsNoTracking().Where(filter).Where(x => x.CompletedOn != null && x.DeletedOn == null)
                join l in context.Set<CheckoutDraftLine>().AsNoTracking() on d.Id equals l.CheckoutDraftId
                group new { l.Name, l.Sku, l.Quantity, Amount = l.UnitPriceCents * l.Quantity } by new { d.Currency, l.ProductId } into g
                select new { g.Key.ProductId, g.Key.Currency, Name = g.Max(x => x.Name), Sku = g.Max(x => x.Sku), Quantity = g.Sum(x => (long)x.Quantity), Amount = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Amount).ThenByDescending(x => x.Quantity).ThenBy(x => x.ProductId).Take(limit).ToListAsync(ct))
        .Select(x => new TopProductRow(x.ProductId, x.Name, x.Sku, x.Currency, x.Quantity, x.Amount)).ToList();

    public async Task<Dictionary<Guid, string>> NamesAsync(string kind, Guid[] ids, CancellationToken ct) => kind switch
    {
        "store" => await context.Set<Location>().AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct),
        "register" => await context.Set<Register>().AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct),
        "cashier" => await context.Set<User>().AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName == "" ? x.UserName : x.DisplayName, ct),
        "category" => await context.Set<Category>().AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public async Task<DataListResponse<PlatformOrganizationSummary>> PlatformSummaryAsync(Guid excludedOrganizationId, DateTime dayStartUtc, Pagination page, CancellationToken ct)
    {
        var organizations = context.Set<Organization>().AsNoTracking().Where(x => x.Id != excludedOrganizationId && (page.SearchString == null || x.Name.Contains(page.SearchString)));
        var count = await organizations.CountAsync(ct);
        var rows = await organizations.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Select(x => new { x.Id, x.Name, x.Currency,
                Stores = context.Set<Location>().Count(s => s.OrganizationId == x.Id),
                Registers = context.Set<Register>().Count(r => context.Set<Location>().Any(s => s.Id == r.LocationId && s.OrganizationId == x.Id)) })
            .ToListAsync(ct);
        var ids = rows.Select(x => x.Id).ToArray();
        var sales = await context.Set<CheckoutDraft>().AsNoTracking().Where(x => ids.Contains(x.OrganizationId) && x.CompletedOn >= dayStartUtc && x.DeletedOn == null)
            .GroupBy(x => new { x.OrganizationId, x.Currency }).Select(g => new { g.Key.OrganizationId, g.Key.Currency, Count = g.Count(), Total = g.Sum(x => x.TotalCents) }).ToListAsync(ct);
        return new(rows.Select(x => new PlatformOrganizationSummary(x.Id, x.Name, x.Currency, x.Stores, x.Registers,
            sales.Where(s => s.OrganizationId == x.Id).OrderBy(s => s.Currency).Select(s => new CurrencyAmount(s.Currency, s.Count, s.Total)).ToArray())).ToList(), count, page.CurrentPage, page.PageSize);
    }
}
