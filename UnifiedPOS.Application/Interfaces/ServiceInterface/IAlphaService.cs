using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OrganizationDTO;
using Discount = UnifiedPOS.Application.DTOs.DiscountDTO;
namespace UnifiedPOS.Application.Interfaces.ServiceInterface;

public interface IAlphaService
{
    Task<ResponseMessage> DiscountsAsync(Guid organizationId, Pagination page, CancellationToken ct);
    Task<ResponseMessage> DiscountAsync(Guid organizationId, Guid id, CancellationToken ct);
    Task<ResponseMessage> SaveDiscountAsync(Guid organizationId, Guid? id, Discount.ConfigurationInput model, long expectedRevision, string key, CancellationToken ct);
    Task<ResponseMessage> DiscountLifecycleAsync(Guid organizationId, Guid id, Discount.LifecycleInput model, string key, CancellationToken ct);
    Task<ResponseMessage> DiscountHistoryAsync(Guid organizationId, Guid id, Pagination page, CancellationToken ct);
    Task<ResponseMessage> DiscountPolicyAsync(Guid organizationId, CancellationToken ct);
    Task<ResponseMessage> SaveDiscountPolicyAsync(Guid organizationId, Discount.PolicyInput model, string key, CancellationToken ct);
    Task<ResponseMessage> DiscountPolicyHistoryAsync(Guid organizationId, Pagination page, CancellationToken ct);
    Task<ResponseMessage> CategoriesAsync(Guid organizationId, Pagination page, CancellationToken ct);
    Task<ResponseMessage> UploadStoreImagesAsync(Guid organizationId, Guid storeId, IReadOnlyList<ImageUpload> files, string key, CancellationToken ct);
    Task<ResponseMessage> DeleteStoreImageAsync(Guid organizationId, Guid storeId, Guid imageId, string key, CancellationToken ct);
    Task<ImageDownload> DownloadStoreImageAsync(Guid storeId, Guid imageId, CancellationToken ct);
    Task<ResponseMessage> SaveStoreMapsAsync(Guid organizationId, Guid storeId, StoreMapsInput model, string key, CancellationToken ct);
    Task<ResponseMessage> AssignRegisterCashiersAsync(Guid storeId, Guid registerId, RegisterCashiersInput model, string key, CancellationToken ct);
    Task<ResponseMessage> InspectRecordAsync(string kind, Guid id, CancellationToken ct);
    Task<ResponseMessage> InspectLegacyAsync(Guid organizationId, string kind, Guid? id, Pagination page, CancellationToken ct);
    Task<ResponseMessage> ContextAsync(CancellationToken ct);
    Task<ResponseMessage> SelectStoreAsync(SelectStoreInput model, string key, CancellationToken ct);
    Task<ResponseMessage> ProductsAsync(Guid organizationId, Guid? storeId, string status, Pagination page, CancellationToken ct);
    Task<ResponseMessage> ProductAsync(Guid id, CancellationToken ct);
    Task<ResponseMessage> LookupProductAsync(Guid registerId, string code, CancellationToken ct);
    Task<ResponseMessage> CreateProductAsync(ProductInput model, string key, CancellationToken ct);
    Task<ResponseMessage> DeleteProductAsync(Guid id, string key, CancellationToken ct);
    Task<ResponseMessage> OrganizationsAsync(Pagination page, CancellationToken ct);
    Task<ResponseMessage> SaveOrganizationAsync(Guid? id, OrganizationInput model, string key, CancellationToken ct);
    Task<ResponseMessage> StoresAsync(Guid organizationId, Pagination page, CancellationToken ct);
    Task<ResponseMessage> SaveStoreAsync(Guid organizationId, Guid? id, LocationRequest model, string key, CancellationToken ct);
    Task<ResponseMessage> RegistersAsync(Guid organizationId, Guid storeId, Pagination page, CancellationToken ct);
    Task<ResponseMessage> SaveRegisterAsync(Guid storeId, Guid? id, RegisterRequest model, string key, CancellationToken ct);
    Task<ResponseMessage> AccountsAsync(Guid organizationId, Guid? storeId, Pagination page, CancellationToken ct);
    Task<ResponseMessage> CreateAccountAsync(Guid organizationId, AccountInput model, string key, CancellationToken ct);
    Task<ResponseMessage> AssignAccountAsync(Guid id, AssignmentInput model, string key, CancellationToken ct);
    Task<ResponseMessage> DeleteRecordAsync(string kind, Guid id, string key, CancellationToken ct);
    Task<ResponseMessage> DraftsAsync(Guid organizationId, Guid? storeId, bool completed, Pagination page, CancellationToken ct);
    Task<ResponseMessage> ActivityAsync(Guid organizationId, Guid? storeId, CancellationToken ct);
    Task<ResponseMessage> InspectDraftAsync(Guid id, CancellationToken ct);
    Task<ResponseMessage> QuoteDraftAsync(Guid id, QuoteInput model, string key, CancellationToken ct);
    Task<ResponseMessage> SaveDraftAsync(Guid id, DraftInput model, string key, CancellationToken ct);
    Task<ResponseMessage> CompleteDraftAsync(Guid id, RevisionInput model, string key, CancellationToken ct);
    Task<ResponseMessage> DeleteDraftAsync(Guid id, RevisionInput model, string key, CancellationToken ct);
}
