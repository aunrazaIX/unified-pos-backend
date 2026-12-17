using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface
{
    /// <summary>Staff-side loyalty data: settings, store profiles, member search, refund exceptions and report figures.</summary>
    public interface ILoyaltyAdminRepository
    {
        Task<Dictionary<string, ProgramSetting>> ListSettingsAsync(Guid organizationId, CancellationToken ct = default);
        void AddSetting(ProgramSetting setting);

        Task<List<StoreRow>> ListStoresAsync(Guid organizationId, CancellationToken ct = default);
        Task<StoreRow?> FindStoreAsync(Guid organizationId, Guid locationId, CancellationToken ct = default);
        Task<LoyaltyStoreProfile?> FindStoreProfileAsync(Guid organizationId, Guid locationId, CancellationToken ct = default);
        Task<List<StoreRow>> ListStoresByIdsAsync(Guid organizationId, IReadOnlyCollection<Guid> locationIds, CancellationToken ct = default);
        Task<bool> StoreCodeTakenAsync(Guid organizationId, string code, Guid exceptLocationId, CancellationToken ct = default);
        void AddStoreProfile(LoyaltyStoreProfile profile);

        Task<List<AdminCustomerRow>> SearchMembersAsync(Guid organizationId, MemberSearch search, int skip, int take, CancellationToken ct = default);
        Task<List<PointLot>> ListLotsAsync(Guid customerId, CancellationToken ct = default);
        Task<List<LedgerEntry>> ListRecentEntriesAsync(Guid customerId, int take, CancellationToken ct = default);

        Task<RefundException?> FindRefundExceptionAsync(Guid organizationId, Guid id, CancellationToken ct = default, bool tracked = true);
        void AddRefundException(RefundException exception);
        Task<List<RefundExceptionSummary>> ListRefundExceptionsAsync(Guid organizationId, RefundExceptionStatus? status, Guid? storeId, CancellationToken ct = default);
        Task<RefundExceptionSummary?> FindRefundExceptionSummaryAsync(Guid organizationId, Guid id, CancellationToken ct = default);

        /// <summary>Refund cents on the sale from exceptions that are not rejected.</summary>
        Task<long> SumActiveRefundCentsAsync(Guid transactionId, CancellationToken ct = default);
        Task<ApprovedRefundPoints> SumApprovedRefundPointsAsync(Guid transactionId, CancellationToken ct = default);

        /// <summary>The earliest expiry among the lots the sale's redemption took points from.</summary>
        Task<DateTimeOffset?> EarliestRedeemedExpiryAsync(Guid transactionId, CancellationToken ct = default);

        Task<ReportFigures> GetReportFiguresAsync(Guid organizationId, DateTimeOffset start, DateTimeOffset end, Guid? storeId, CancellationToken ct = default);
    }
}
