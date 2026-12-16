using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<DataListResponse<PlatformExceptionItem>> PlatformExceptionsAsync(Guid? organizationId, Guid? storeId,
        string? currency, DateTime now, int days, Pagination page, CancellationToken ct)
    {
        var since = now.AddDays(-days);
        var approvals = context.Set<DiscountApproval>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            x.UsedOn == null && x.ExpiresOn > now && currency == null)
            .Select(x => new PlatformExceptionItem("discount-approval", x.Id, x.OrganizationId, x.StoreId,
                "Manual discount approval pending", "Approved and not yet used.", null, null, x.CreatedOn, x.DraftId));
        var refunds = context.Set<AlphaRefund>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            (currency == null || x.Currency == currency) && x.CreatedOn >= since)
            .Select(x => new PlatformExceptionItem(x.Kind, x.Id, x.OrganizationId, x.StoreId,
                "Sale refunded or voided", "Receipt refund or void.", x.AmountCents, x.Currency, x.CreatedOn, x.SaleId));
        var stock = context.Set<StockMovement>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            x.CreatedOn >= since && x.DraftId == null && currency == null)
            .Select(x => new PlatformExceptionItem("stock-adjustment", x.Id, x.OrganizationId, x.StoreId,
                "Manual stock adjustment", x.Reason, null, null, x.CreatedOn, x.ProductId));
        var variances = context.Set<CashShift>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            (currency == null || x.Currency == currency) && x.ClosedOn >= since && x.VarianceCents != null && x.VarianceCents != 0)
            .Select(x => new PlatformExceptionItem("cash-variance", x.Id, x.OrganizationId, x.StoreId,
                "Cash variance at shift close", "Counted cash differs from expected cash.", x.VarianceCents, x.Currency, x.ClosedOn!.Value, x.RegisterId));
        var stale = now.AddHours(-24);
        var shifts = context.Set<CashShift>().AsNoTracking().Where(x =>
            (organizationId == null || x.OrganizationId == organizationId) && (storeId == null || x.StoreId == storeId) &&
            (currency == null || x.Currency == currency) && x.ClosedOn == null && x.CreatedOn < stale)
            .Select(x => new PlatformExceptionItem("day-close", x.Id, x.OrganizationId, x.StoreId,
                "Shift still open", "Shift opened more than 24 hours ago.", null, x.Currency, x.CreatedOn, x.RegisterId));
        var query = approvals.Concat(refunds).Concat(stock).Concat(variances).Concat(shifts);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(rows, count, page.CurrentPage, page.PageSize);
    }

    public async Task<DataListResponse<TopCustomer>> PlatformCustomersAsync(ReportScope scope, string? currency, Pagination page, CancellationToken ct)
    {
        var grouped = ScopedSales(scope).Where(x => x.CustomerId != null && (currency == null || x.Currency == currency))
            .GroupBy(x => new { x.OrganizationId, x.StoreId, x.Currency, x.CustomerId })
            .Select(g => new TopCustomer(g.Key.CustomerId!.Value, g.Max(x => x.CustomerName) ?? "", g.Key.Currency,
                g.Count(), g.Sum(x => x.TotalCents), g.Key.OrganizationId, g.Key.StoreId));
        var count = await grouped.CountAsync(ct);
        var rows = await grouped.OrderByDescending(x => x.AmountCents).ThenBy(x => x.OrganizationId).ThenBy(x => x.StoreId).ThenBy(x => x.CustomerId)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(rows, count, page.CurrentPage, page.PageSize);
    }

    public async Task<DataListResponse<PlatformTopProductRow>> PlatformTopProductsAsync(ReportScope scope, string? currency, Pagination page, CancellationToken ct)
    {
        var grouped = from sale in ScopedSales(scope).Where(x => currency == null || x.Currency == currency)
                      join line in context.Set<CheckoutDraftLine>().AsNoTracking() on sale.Id equals line.CheckoutDraftId
                      group new { line.Name, line.Sku, line.Quantity, Amount = line.UnitPriceCents * line.Quantity }
                        by new { sale.OrganizationId, sale.StoreId, line.ProductId, sale.Currency } into g
                      select new PlatformTopProductRow(g.Key.OrganizationId, g.Key.StoreId, g.Key.ProductId,
                          g.Max(x => x.Name) ?? "", g.Max(x => x.Sku) ?? "", g.Key.Currency, g.Sum(x => (long)x.Quantity), g.Sum(x => x.Amount));
        var count = await grouped.CountAsync(ct);
        var rows = await grouped.OrderByDescending(x => x.AmountCents).ThenBy(x => x.OrganizationId).ThenBy(x => x.StoreId).ThenBy(x => x.ProductId)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(rows, count, page.CurrentPage, page.PageSize);
    }
}
