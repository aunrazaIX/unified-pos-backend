using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<DataListResponse<DiscountSummary>> DiscountDirectoryAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        var search = page.SearchString?.ToUpperInvariant();
        var query = context.Set<DiscountConfiguration>().AsNoTracking().Where(x => x.OrganizationId == organizationId && (search == null || x.Name.ToUpper().Contains(search)));
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.Name.ToUpper()).ThenBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Select(x => new DiscountSummary(x.Id, x.OrganizationId, x.Name, x.Type, x.Currency, x.State, x.Revision, x.State == UnifiedPOS.Application.Services.DiscountEngine.ActiveState)).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    public async Task<DataListResponse<DiscountConfigurationVersion>> DiscountVersionsAsync(Guid organizationId, Guid discountId, Pagination page, CancellationToken ct)
    {
        var query = context.Set<DiscountConfigurationVersion>().AsNoTracking().Where(x => x.OrganizationId == organizationId && x.DiscountId == discountId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Revision).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    public async Task<DataListResponse<DiscountExclusionPolicyVersion>> DiscountPolicyVersionsAsync(Guid organizationId, Guid policyId, Pagination page, CancellationToken ct)
    {
        var query = context.Set<DiscountExclusionPolicyVersion>().AsNoTracking().Where(x => x.OrganizationId == organizationId && x.PolicyId == policyId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Revision).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    public Task<List<DiscountReference>> DiscountReferencesAsync(Guid organizationId, Guid? discountId, Guid? policyId, CancellationToken ct)
    {
        if (discountId.HasValue == policyId.HasValue) throw new ArgumentException("Choose exactly one reference owner.");
        return context.Set<DiscountReference>().Where(x => x.OrganizationId == organizationId && x.DiscountId == discountId && x.PolicyId == policyId).ToListAsync(ct);
    }
    public async Task<ReferenceCatalog> DiscountReferenceCatalogAsync(Guid organizationId, Guid[] storeIds, Guid[] categoryIds, Guid[] productIds, CancellationToken ct)
    {
        var stores = await context.Set<Location>().AsNoTracking().Where(x => x.OrganizationId == organizationId && storeIds.Contains(x.Id) && x.IsActive).Select(x => x.Id).ToArrayAsync(ct);
        var categories = await context.Set<Category>().AsNoTracking().Where(x => x.OrganizationId == organizationId && categoryIds.Contains(x.Id)).Select(x => x.Id).ToArrayAsync(ct);
        var products = await context.Set<Product>().AsNoTracking().Where(x => x.OrganizationId == organizationId && productIds.Contains(x.Id))
            .Select(x => new ProductReference(x.Id, x.CategoryId, x.IsActive && x.MergedIntoId == null && x.MinimumAge == 0)).ToArrayAsync(ct);
        return new(stores, categories, products);
    }
}
