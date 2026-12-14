using System.Linq.Expressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.DiscountDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface;

public interface IAlphaRepository
{
    Task<DataListResponse<DiscountSummary>> DiscountDirectoryAsync(Guid organizationId, Pagination page, CancellationToken ct);
    Task<DataListResponse<DiscountConfigurationVersion>> DiscountVersionsAsync(Guid organizationId, Guid discountId, Pagination page, CancellationToken ct);
    Task<DataListResponse<DiscountExclusionPolicyVersion>> DiscountPolicyVersionsAsync(Guid organizationId, Guid policyId, Pagination page, CancellationToken ct);
    Task<List<DiscountReference>> DiscountReferencesAsync(Guid organizationId, Guid? discountId, Guid? policyId, CancellationToken ct);
    Task<ReferenceCatalog> DiscountReferenceCatalogAsync(Guid organizationId, Guid[] storeIds, Guid[] categoryIds, Guid[] productIds, CancellationToken ct);
    Task<DataListResponse<CategoryView>> CategoriesAsync(Guid organizationId, Pagination page, CancellationToken ct);
    Task<List<StoreLocationImage>> StoreImagesAsync(Guid storeId, CancellationToken ct);
    Task<DataListResponse<object>> InspectLegacyAsync(Guid organizationId, string kind, Guid? id, Pagination page, CancellationToken ct);
    Task<T?> FindAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity;
    Task<bool> AnyAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity;
    Task<DataListResponse<TResult>> PageAsync<T, TResult>(Expression<Func<T, bool>> filter, Expression<Func<T, TResult>> select, Pagination page, CancellationToken ct) where T : Entity;
    void Add<T>(T entity) where T : Entity;
    void Remove<T>(T entity) where T : Entity;
    Task<CheckoutDraft?> FindDraftAsync(Guid id, CancellationToken ct);
    Task<List<TResult>> ListAsync<T, TResult>(Expression<Func<T, bool>> filter, Expression<Func<T, TResult>> select, int take, CancellationToken ct) where T : Entity;
    Task<List<ShiftSales>> ShiftSalesAsync(Guid[] shiftIds, CancellationToken ct);
    Task<List<CurrencyTotals>> CompletedTotalsAsync(Expression<Func<CheckoutDraft, bool>> filter, CancellationToken ct);
    Task<DataListResponse<StoreDayClose>> DayClosesAsync(Guid storeId, Pagination page, CancellationToken ct);
    Task<DataListResponse<DraftView>> DraftsAsync(Expression<Func<CheckoutDraft, bool>> filter, Pagination page, CancellationToken ct);
    Task<List<ActivityView>> ActivityAsync(Expression<Func<CheckoutDraft, bool>> filter, CancellationToken ct);
    Task<List<User>> RegisterCashiersAsync(Guid storeId, Guid registerId, Guid[] ids, CancellationToken ct);
    Task<List<Session>> ActiveSessionsAsync(Guid[] userIds, CancellationToken ct);
    Task DeleteOrganizationDependentsAsync(Guid organizationId, CancellationToken ct);
    Task<bool> HasDependenciesAsync(string kind, Guid id, CancellationToken ct);
}
