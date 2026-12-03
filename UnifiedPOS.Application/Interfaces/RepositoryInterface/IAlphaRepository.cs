using System.Linq.Expressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface;

public interface IAlphaRepository
{
    Task<DataListResponse<CategoryView>> CategoriesAsync(Guid organizationId, Pagination page, CancellationToken ct);
    Task<List<StoreLocationImage>> StoreImagesAsync(Guid storeId, CancellationToken ct);
    Task<DataListResponse<object>> InspectLegacyAsync(Guid organizationId, string kind, Guid? id, Pagination page, CancellationToken ct);
    Task<T?> FindAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity;
    Task<bool> AnyAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity;
    Task<DataListResponse<TResult>> PageAsync<T, TResult>(Expression<Func<T, bool>> filter, Expression<Func<T, TResult>> select, Pagination page, CancellationToken ct) where T : Entity;
    void Add<T>(T entity) where T : Entity;
    void Remove<T>(T entity) where T : Entity;
    Task<CheckoutDraft?> FindDraftAsync(Guid id, CancellationToken ct);
    Task<DataListResponse<DraftView>> DraftsAsync(Expression<Func<CheckoutDraft, bool>> filter, Pagination page, CancellationToken ct);
    Task<List<ActivityView>> ActivityAsync(Expression<Func<CheckoutDraft, bool>> filter, CancellationToken ct);
    Task<List<User>> RegisterCashiersAsync(Guid storeId, Guid registerId, Guid[] ids, CancellationToken ct);
    Task<List<Session>> ActiveSessionsAsync(Guid[] userIds, CancellationToken ct);
    Task DeleteOrganizationDependentsAsync(Guid organizationId, CancellationToken ct);
    Task<bool> HasDependenciesAsync(string kind, Guid id, CancellationToken ct);
}
