using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>Stores and current offers of an organization's program, and the store-entry push (BR-M02, BR-M03).</summary>
    public interface ILoyaltyCatalogService
    {
        /// <summary>Active stores set up for loyalty, with their geofence radius.</summary>
        Task<IReadOnlyList<StoreView>> ListStoresAsync(Guid organizationId, CancellationToken ct);

        /// <summary>Promotions running now, highest priority then newest first, optionally at one store.</summary>
        Task<IReadOnlyList<Promotion>> ListActivePromotionsAsync(Guid organizationId, Guid? storeId, CancellationToken ct);

        Task<GeofenceResult> HandleStoreEnterAsync(Guid customerId, Guid storeId, CancellationToken ct);
    }
}
