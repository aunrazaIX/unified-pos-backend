using UnifiedPOS.Application.LoyaltyProgram;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>Staff views of loyalty members and manual point corrections.</summary>
    public interface ILoyaltyCustomerAdminService
    {
        Task<Page<AdminCustomerRow>> SearchAsync(string? q, int page, int pageSize, CancellationToken ct);
        Task<AdminCustomerDetail> GetDetailAsync(Guid customerId, CancellationToken ct);
        Task<AdjustmentResult> AdjustAsync(Guid customerId, int points, string reason, CancellationToken ct);
    }
}
