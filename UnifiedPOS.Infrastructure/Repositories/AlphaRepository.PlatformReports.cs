using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    private enum ExceptionSource { DiscountApproval, Refund, StockAdjustment, CashVariance, OpenShift }

    // Set operations need plain columns on every branch; titles and records are attached after paging in SQL.
    private sealed class ExceptionRow
    {
        public ExceptionSource Source { get; set; }
        public string Kind { get; set; } = "";
        public Guid Id { get; set; }
        public Guid OrganizationId { get; set; }
        public Guid StoreId { get; set; }
        public string Detail { get; set; } = "";
        public long? AmountCents { get; set; }
        public string? Currency { get; set; }
        public DateTime CreatedAt { get; set; }
        public Guid EntityId { get; set; }
    }

    public async Task<DataListResponse<PlatformExceptionItem>> PlatformExceptionsAsync(Guid? organizationId, Guid? storeId,
        string? currency, DateTime now, int days, Pagination page, CancellationToken ct)
    {
        var since = now.AddDays(-days);
        var stale = now.AddHours(-24);
        var approvals = context.Set<DiscountApproval>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            x.UsedOn == null && x.ExpiresOn > now && currency == null)
            .Select(x => new ExceptionRow { Source = ExceptionSource.DiscountApproval, Kind = "discount-approval", Id = x.Id, OrganizationId = x.OrganizationId,
                StoreId = x.StoreId, Detail = "", AmountCents = null, Currency = null, CreatedAt = x.CreatedOn, EntityId = x.DraftId });
        var refunds = context.Set<AlphaRefund>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            (currency == null || x.Currency == currency) && x.CreatedOn >= since)
            .Select(x => new ExceptionRow { Source = ExceptionSource.Refund, Kind = x.Kind, Id = x.Id, OrganizationId = x.OrganizationId,
                StoreId = x.StoreId, Detail = "", AmountCents = x.AmountCents, Currency = x.Currency, CreatedAt = x.CreatedOn, EntityId = x.SaleId });
        var stock = context.Set<StockMovement>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            x.CreatedOn >= since && x.DraftId == null && currency == null)
            .Select(x => new ExceptionRow { Source = ExceptionSource.StockAdjustment, Kind = "stock-adjustment", Id = x.Id, OrganizationId = x.OrganizationId,
                StoreId = x.StoreId, Detail = x.Reason, AmountCents = null, Currency = null, CreatedAt = x.CreatedOn, EntityId = x.ProductId });
        var variances = context.Set<CashShift>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            (currency == null || x.Currency == currency) && x.ClosedOn >= since && x.VarianceCents != null && x.VarianceCents != 0)
            .Select(x => new ExceptionRow { Source = ExceptionSource.CashVariance, Kind = "cash-variance", Id = x.Id, OrganizationId = x.OrganizationId,
                StoreId = x.StoreId, Detail = "", AmountCents = x.VarianceCents, Currency = x.Currency, CreatedAt = x.ClosedOn!.Value, EntityId = x.RegisterId });
        var shifts = context.Set<CashShift>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            (currency == null || x.Currency == currency) && x.ClosedOn == null && x.CreatedOn < stale)
            .Select(x => new ExceptionRow { Source = ExceptionSource.OpenShift, Kind = "day-close", Id = x.Id, OrganizationId = x.OrganizationId,
                StoreId = x.StoreId, Detail = "", AmountCents = null, Currency = x.Currency, CreatedAt = x.CreatedOn, EntityId = x.RegisterId });
        var query = approvals.Concat(refunds).Concat(stock).Concat(variances).Concat(shifts);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(rows.Select(ToExceptionItem).ToList(), count, page.CurrentPage, page.PageSize);
    }

    private static PlatformExceptionItem ToExceptionItem(ExceptionRow x) => x.Source switch
    {
        ExceptionSource.DiscountApproval => new(x.Kind, x.Id, x.OrganizationId, x.StoreId, "Manual discount approval pending", "Approved and not yet used.", null, null, x.CreatedAt, x.EntityId),
        ExceptionSource.Refund => new(x.Kind, x.Id, x.OrganizationId, x.StoreId, "Sale refunded or voided", "Receipt refund or void.", x.AmountCents, x.Currency, x.CreatedAt, x.EntityId),
        ExceptionSource.StockAdjustment => new(x.Kind, x.Id, x.OrganizationId, x.StoreId, "Manual stock adjustment", x.Detail, null, null, x.CreatedAt, x.EntityId),
        ExceptionSource.CashVariance => new(x.Kind, x.Id, x.OrganizationId, x.StoreId, "Cash variance at shift close", "Counted cash differs from expected cash.", x.AmountCents, x.Currency, x.CreatedAt, x.EntityId),
        ExceptionSource.OpenShift => new(x.Kind, x.Id, x.OrganizationId, x.StoreId, "Shift still open", "Shift opened more than 24 hours ago.", null, x.Currency, x.CreatedAt, x.EntityId),
        _ => throw new ArgumentOutOfRangeException(nameof(x), x.Source, "Unknown exception source.")
    };

    public async Task<DataListResponse<TopCustomer>> PlatformCustomersAsync(ReportScope scope, string? currency, Pagination page, CancellationToken ct)
    {
        var grouped = ScopedSales(scope).Where(x => x.CustomerId != null && (currency == null || x.Currency == currency))
            .GroupBy(x => new { x.OrganizationId, x.StoreId, x.Currency, x.CustomerId })
            // Ordering and paging run over translatable aggregates; records and name fallbacks are built after materializing.
            .Select(g => new { g.Key.OrganizationId, g.Key.StoreId, g.Key.Currency, CustomerId = g.Key.CustomerId!.Value,
                Name = g.Max(x => x.CustomerName), SalesCount = g.Count(), AmountCents = g.Sum(x => x.TotalCents) });
        var count = await grouped.CountAsync(ct);
        var rows = await grouped.OrderByDescending(x => x.AmountCents).ThenBy(x => x.OrganizationId).ThenBy(x => x.StoreId).ThenBy(x => x.CustomerId)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(rows.Select(x => new TopCustomer(x.CustomerId, x.Name ?? "", x.Currency, x.SalesCount, x.AmountCents, x.OrganizationId, x.StoreId)).ToList(),
            count, page.CurrentPage, page.PageSize);
    }

    public async Task<DataListResponse<PlatformTopProductRow>> PlatformTopProductsAsync(ReportScope scope, string? currency, Pagination page, CancellationToken ct)
    {
        var grouped = from sale in ScopedSales(scope).Where(x => currency == null || x.Currency == currency)
                      join line in context.Set<CheckoutDraftLine>().AsNoTracking() on sale.Id equals line.CheckoutDraftId
                      group new { line.Name, line.Sku, line.Quantity, Amount = line.UnitPriceCents * line.Quantity }
                        by new { sale.OrganizationId, sale.StoreId, line.ProductId, sale.Currency } into g
                      // Ordering and paging run over translatable aggregates; records and name fallbacks are built after materializing.
                      select new { g.Key.OrganizationId, g.Key.StoreId, g.Key.ProductId, g.Key.Currency, Name = g.Max(x => x.Name), Sku = g.Max(x => x.Sku),
                          Quantity = g.Sum(x => (long)x.Quantity), AmountCents = g.Sum(x => x.Amount) };
        var count = await grouped.CountAsync(ct);
        // Same order as the organization top-products report: amount, then quantity, then a stable identity.
        var rows = await grouped.OrderByDescending(x => x.AmountCents).ThenByDescending(x => x.Quantity)
            .ThenBy(x => x.OrganizationId).ThenBy(x => x.StoreId).ThenBy(x => x.ProductId).ThenBy(x => x.Currency)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(rows.Select(x => new PlatformTopProductRow(x.OrganizationId, x.StoreId, x.ProductId, x.Name ?? "", x.Sku ?? "", x.Currency, x.Quantity, x.AmountCents)).ToList(),
            count, page.CurrentPage, page.PageSize);
    }
}
