using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>Mirrored Modisoft promotions (BR-M01 to BR-M04): admin upkeep.</summary>
    public interface ILoyaltyPromotionAdminService
    {
        Task<IReadOnlyList<Promotion>> ListAsync(CancellationToken ct);
        Task<Promotion> GetAsync(Guid promotionId, CancellationToken ct);
        Task<Promotion> CreateAsync(PromotionInput input, CancellationToken ct);
        Task<Promotion> UpdateAsync(Guid promotionId, PromotionInput input, CancellationToken ct);
        Task DeactivateAsync(Guid promotionId, CancellationToken ct);
    }
}
