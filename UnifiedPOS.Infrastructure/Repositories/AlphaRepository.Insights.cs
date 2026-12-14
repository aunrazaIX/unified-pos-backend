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

    public async Task<List<SalesBucket>> SalesBucketsAsync(Expression<Func<CheckoutDraft, bool>> filter, string groupBy, CancellationToken ct)
    {
        var sales = context.Set<CheckoutDraft>().AsNoTracking().Where(filter).Where(x => x.CompletedOn != null && x.DeletedOn == null);
        switch (groupBy)
        {
            case "day":
                return (await sales.GroupBy(x => new { x.Currency, Day = x.CompletedOn!.Value.Date })
                    .Select(g => new { g.Key.Currency, g.Key.Day, Count = g.Count(), Total = g.Sum(x => x.TotalCents), Subtotal = g.Sum(x => x.SubtotalCents), Tax = g.Sum(x => x.TaxAmountCents), Cash = g.Sum(x => x.PlannedCashCents), Card = g.Sum(x => x.PlannedCardCents) })
                    .ToListAsync(ct)).Select(x => new SalesBucket(x.Currency, x.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), x.Count, x.Total, x.Subtotal, x.Tax, x.Cash, x.Card)).ToList();
            case "hour":
                return (await sales.GroupBy(x => new { x.Currency, Day = x.CompletedOn!.Value.Date, x.CompletedOn!.Value.Hour })
                    .Select(g => new { g.Key.Currency, g.Key.Day, g.Key.Hour, Count = g.Count(), Total = g.Sum(x => x.TotalCents), Subtotal = g.Sum(x => x.SubtotalCents), Tax = g.Sum(x => x.TaxAmountCents), Cash = g.Sum(x => x.PlannedCashCents), Card = g.Sum(x => x.PlannedCardCents) })
                    .ToListAsync(ct)).Select(x => new SalesBucket(x.Currency, x.Day.AddHours(x.Hour).ToString("yyyy-MM-dd'T'HH':00Z'", CultureInfo.InvariantCulture), x.Count, x.Total, x.Subtotal, x.Tax, x.Cash, x.Card)).ToList();
            case "store": return await IdBucketsAsync(sales.Select(x => new IdSale(x.StoreId, x.Currency, x.TotalCents, x.SubtotalCents, x.TaxAmountCents, x.PlannedCashCents, x.PlannedCardCents)), ct);
            case "register": return await IdBucketsAsync(sales.Select(x => new IdSale(x.RegisterId, x.Currency, x.TotalCents, x.SubtotalCents, x.TaxAmountCents, x.PlannedCashCents, x.PlannedCardCents)), ct);
            case "cashier": return await IdBucketsAsync(sales.Select(x => new IdSale(x.CashierId, x.Currency, x.TotalCents, x.SubtotalCents, x.TaxAmountCents, x.PlannedCashCents, x.PlannedCardCents)), ct);
            case "category":
                // Category rows carry pre-discount, pre-tax line amounts; tax and tenders are not allocated to lines.
                var lines = from d in sales
                            join l in context.Set<CheckoutDraftLine>().AsNoTracking() on d.Id equals l.CheckoutDraftId
                            join p in context.Set<Product>().AsNoTracking() on l.ProductId equals p.Id
                            select new { d.Id, d.Currency, p.CategoryId, Amount = l.UnitPriceCents * l.Quantity };
                return (await lines.GroupBy(x => new { x.Currency, x.CategoryId })
                    .Select(g => new { g.Key.Currency, g.Key.CategoryId, Count = g.Select(x => x.Id).Distinct().Count(), Total = g.Sum(x => x.Amount) })
                    .ToListAsync(ct)).Select(x => new SalesBucket(x.Currency, x.CategoryId.ToString(), x.Count, x.Total, x.Total, 0, 0, 0)).ToList();
            default: throw new ArgumentOutOfRangeException(nameof(groupBy));
        }
    }

    private sealed record IdSale(Guid Id, string Currency, long Total, long Subtotal, long Tax, long Cash, long Card);

    private static async Task<List<SalesBucket>> IdBucketsAsync(IQueryable<IdSale> sales, CancellationToken ct) =>
        (await sales.GroupBy(x => new { x.Currency, x.Id })
            .Select(g => new { g.Key.Currency, g.Key.Id, Count = g.Count(), Total = g.Sum(x => x.Total), Subtotal = g.Sum(x => x.Subtotal), Tax = g.Sum(x => x.Tax), Cash = g.Sum(x => x.Cash), Card = g.Sum(x => x.Card) })
            .ToListAsync(ct)).Select(x => new SalesBucket(x.Currency, x.Id.ToString(), x.Count, x.Total, x.Subtotal, x.Tax, x.Cash, x.Card)).ToList();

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
