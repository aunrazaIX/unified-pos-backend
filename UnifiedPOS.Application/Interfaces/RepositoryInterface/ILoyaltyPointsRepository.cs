using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface
{
    public interface ILoyaltyPointsRepository
    {
        /// <summary>Active lots that haven't passed their expiry; lots past expiry wait for the expiry job and can't be spent.</summary>
        Task<List<PointLot>> ListSpendableLotsAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default, bool tracked = true);
        Task<int> SumSpendablePointsAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default);
        Task<int> SumLedgerBalanceAsync(Guid customerId, CancellationToken ct = default);
        void AddLot(PointLot lot);
        void AddLedgerEntry(LedgerEntry entry);
        Task<List<LedgerActivityRow>> PageActivityAsync(Guid customerId, int skip, int take, CancellationToken ct = default);
        Task<Dictionary<Guid, string>> StoreNamesByTransactionAsync(IReadOnlyCollection<Guid> transactionIds, CancellationToken ct = default);
        Task<List<InvariantViolation>> FindInvariantViolationsAsync(Guid organizationId, Guid? customerId, CancellationToken ct = default);

        /// <summary>Customers of the organization with active lots past their expiry.</summary>
        Task<List<Guid>> ListCustomersWithDueLotsAsync(Guid organizationId, DateTimeOffset now, CancellationToken ct = default);
        Task<List<PointLot>> ListDueLotsAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default);

        /// <summary>Active lots expiring between now and the cutoff that haven't been reminded yet.</summary>
        Task<List<PointLot>> ListReminderLotsAsync(Guid organizationId, DateTimeOffset now, DateTimeOffset cutoff, CancellationToken ct = default);
    }
}
