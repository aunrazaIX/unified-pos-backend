using System.Linq.Expressions;
using UnifiedPOS.Domain.Loyalty.Entities;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface
{
    public interface ILoyaltySalesRepository
    {
        /// <summary>One sale with its lines.</summary>
        Task<LoyaltyTransaction?> FindSaleAsync(Expression<Func<LoyaltyTransaction, bool>> filter, CancellationToken ct = default, bool tracked = true);
        void AddSale(LoyaltyTransaction sale);

        /// <summary>A store's sales with their lines in a time window, newest first.</summary>
        Task<List<LoyaltyTransaction>> ListSalesAsync(Guid storeId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);

        /// <summary>True while the sale has a refund exception that is logged or approved.</summary>
        Task<bool> HasOpenRefundExceptionAsync(Guid transactionId, CancellationToken ct = default);

        /// <summary>The redeem ledger entries of a sale: each names the lot the points came from.</summary>
        Task<List<LedgerEntry>> ListRedeemEntriesAsync(Guid transactionId, CancellationToken ct = default);
        Task<Dictionary<Guid, PointLot>> ListLotsAsync(IReadOnlyCollection<Guid> lotIds, CancellationToken ct = default);

        /// <summary>The lot a sale's earned points went into, so a void takes from it first.</summary>
        Task<Guid?> FindEarnLotIdAsync(Guid transactionId, CancellationToken ct = default);

        /// <summary>Whether the exception is the sale-reference collision of two registers committing at once.</summary>
        bool IsDuplicateSaleReference(Exception failure);
    }
}
