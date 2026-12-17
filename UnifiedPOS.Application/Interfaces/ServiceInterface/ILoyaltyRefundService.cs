using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>Manual refund exceptions: a manager logs, an admin approves or rejects (BR-V02 to BR-V05).</summary>
    public interface ILoyaltyRefundService
    {
        Task<IReadOnlyList<RefundExceptionSummary>> ListAsync(RefundExceptionStatus? status, Guid? storeId, CancellationToken ct);
        Task<RefundExceptionSummary> LogAsync(Guid transactionId, long refundCents, string note, CancellationToken ct);
        Task<RefundExceptionSummary> ApproveAsync(Guid refundExceptionId, int? reverseOverride, int? restoreOverride, CancellationToken ct);
        Task<RefundExceptionSummary> RejectAsync(Guid refundExceptionId, CancellationToken ct);
    }
}
