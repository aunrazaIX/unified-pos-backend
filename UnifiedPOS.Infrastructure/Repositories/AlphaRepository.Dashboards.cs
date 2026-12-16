using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<List<DiscountReportRow>> DiscountUsageAsync(ReportScope scope, CancellationToken ct) =>
        (await (from d in ScopedSales(scope)
                join a in context.Set<CheckoutDraftDiscount>().AsNoTracking() on d.Id equals a.CheckoutDraftId
                group new { a.Name, a.AmountCents } by new { a.DiscountId, a.Source, d.Currency,
                    // A projected Guid.Empty literal reaches SQL Server as nvarchar; without identifiers the organization column is constant.
                    d.OrganizationId, StoreId = scope.IncludeIdentifiers ? d.StoreId : d.OrganizationId } into g
                select new { g.Key.DiscountId, g.Key.Source, g.Key.Currency, g.Key.OrganizationId, g.Key.StoreId,
                    Name = g.Max(x => x.Name), Uses = g.Count(), Amount = g.Sum(x => x.AmountCents) })
            .ToListAsync(ct))
        .OrderBy(x => x.Currency, StringComparer.Ordinal).ThenByDescending(x => x.Amount).ThenBy(x => x.Name, StringComparer.Ordinal)
        .Select(x => new DiscountReportRow(x.DiscountId, x.Name, x.Source, x.Currency, x.Uses, x.Amount,
            scope.IncludeIdentifiers ? x.OrganizationId : null, scope.IncludeIdentifiers ? x.StoreId : null)).ToList();

    public Task<int> ManualApprovalsAsync(ReportScope scope, CancellationToken ct) => context.Set<DiscountApproval>().AsNoTracking()
        .CountAsync(x => (scope.OrganizationId == Guid.Empty || x.OrganizationId == scope.OrganizationId) && x.CreatedOn >= scope.From && x.CreatedOn < scope.To && (scope.StoreId == null || x.StoreId == scope.StoreId), ct);

    // New customers made their first completed purchase in the organization inside the range; returning ones bought before it.
    public async Task<(int Identified, int Anonymous, int Customers, int New)> CustomerStatsAsync(ReportScope scope, string? currency, CancellationToken ct)
    {
        var sales = ScopedSales(scope).Where(x => currency == null || x.Currency == currency);
        var identified = await sales.CountAsync(x => x.CustomerId != null, ct);
        var anonymous = await sales.CountAsync(x => x.CustomerId == null, ct);
        var customers = sales.Where(x => x.CustomerId != null).Select(x => x.CustomerId!.Value).Distinct();
        var firstPurchases = context.Set<CheckoutDraft>().AsNoTracking()
            .Where(x => (scope.OrganizationId == Guid.Empty || x.OrganizationId == scope.OrganizationId) && x.CompletedOn != null && x.DeletedOn == null && x.CustomerId != null && customers.Contains(x.CustomerId.Value))
            .GroupBy(x => x.CustomerId!.Value).Select(g => g.Min(x => x.CompletedOn!.Value));
        return (identified, anonymous, await customers.CountAsync(ct), await firstPurchases.CountAsync(x => x >= scope.From, ct));
    }

    public async Task<List<TopCustomer>> TopCustomersAsync(ReportScope scope, string currency, int limit, CancellationToken ct) =>
        (await ScopedSales(scope).Where(x => x.CustomerId != null && x.Currency == currency)
            .GroupBy(x => x.CustomerId!.Value)
            .Select(g => new { CustomerId = g.Key, Name = g.Max(x => x.CustomerName), Count = g.Count(), Amount = g.Sum(x => x.TotalCents) })
            .OrderByDescending(x => x.Amount).ThenBy(x => x.CustomerId).Take(limit).ToListAsync(ct))
        .Select(x => new TopCustomer(x.CustomerId, x.Name ?? "", currency, x.Count, x.Amount)).ToList();

    public Task<List<string>> SaleCurrenciesAsync(ReportScope scope, CancellationToken ct) =>
        ScopedSales(scope).Select(x => x.Currency).Distinct().OrderBy(x => x).ToListAsync(ct);

    // Completed sale counts per store and UTC hour, so callers can fold them into each store's local business day.
    public async Task<List<(Guid StoreId, DateTime HourUtc, int Count)>> SalesByStoreHourAsync(Guid organizationId, Guid? storeId, DateTime from, DateTime to, CancellationToken ct) =>
        (await context.Set<CheckoutDraft>().AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.CompletedOn >= from && x.CompletedOn < to && x.DeletedOn == null && (storeId == null || x.StoreId == storeId))
            .GroupBy(x => new { x.StoreId, x.CompletedOn!.Value.Year, x.CompletedOn!.Value.Month, x.CompletedOn!.Value.Day, x.CompletedOn!.Value.Hour })
            .Select(g => new { g.Key.StoreId, g.Key.Year, g.Key.Month, g.Key.Day, g.Key.Hour, Count = g.Count() }).ToListAsync(ct))
        .Select(x => (x.StoreId, new DateTime(x.Year, x.Month, x.Day, x.Hour, 0, 0, DateTimeKind.Utc), x.Count)).ToList();

    public Task<DateTime?> LastSaleAtAsync(Guid storeId, CancellationToken ct) => context.Set<CheckoutDraft>().AsNoTracking()
        .Where(x => x.StoreId == storeId && x.CompletedOn != null && x.DeletedOn == null).MaxAsync(x => x.CompletedOn, ct);
}
