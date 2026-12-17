using System.Linq.Expressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Infrastructure.Repositories
{
    public class LoyaltySalesRepository(POSContext context) : ILoyaltySalesRepository
    {
        // SQL Server: 2601 unique index, 2627 unique constraint.
        private static readonly int[] _uniqueViolationNumbers = [2601, 2627];

        public Task<LoyaltyTransaction?> FindSaleAsync(Expression<Func<LoyaltyTransaction, bool>> filter, CancellationToken ct = default, bool tracked = true)
        {
            IQueryable<LoyaltyTransaction> query = context.Set<LoyaltyTransaction>().Include(t => t.Lines);
            return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(filter, ct);
        }

        public void AddSale(LoyaltyTransaction sale) => context.Set<LoyaltyTransaction>().Add(sale);

        public Task<List<LoyaltyTransaction>> ListSalesAsync(Guid storeId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
            context.Set<LoyaltyTransaction>().AsNoTracking().Include(t => t.Lines)
                .Where(t => t.StoreId == storeId && t.OccurredAt >= from && t.OccurredAt < to)
                .OrderByDescending(t => t.OccurredAt)
                .ToListAsync(ct);

        public Task<bool> HasOpenRefundExceptionAsync(Guid transactionId, CancellationToken ct = default) =>
            context.Set<RefundException>().AnyAsync(r => r.TransactionId == transactionId && r.Status != RefundExceptionStatus.Rejected, ct);

        public Task<List<LedgerEntry>> ListRedeemEntriesAsync(Guid transactionId, CancellationToken ct = default) =>
            context.Set<LedgerEntry>().AsNoTracking()
                .Where(e => e.TransactionId == transactionId && e.EntryType == LedgerEntryType.Redeem)
                .ToListAsync(ct);

        public Task<Dictionary<Guid, PointLot>> ListLotsAsync(IReadOnlyCollection<Guid> lotIds, CancellationToken ct = default) =>
            context.Set<PointLot>().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);

        public Task<Guid?> FindEarnLotIdAsync(Guid transactionId, CancellationToken ct = default) =>
            context.Set<PointLot>()
                .Where(l => l.Source == PointLotSource.Earn && l.SourceRef == transactionId)
                .Select(l => (Guid?)l.Id)
                .FirstOrDefaultAsync(ct);

        public bool IsDuplicateSaleReference(Exception failure) =>
            failure is DbUpdateException { InnerException: SqlException sql } && _uniqueViolationNumbers.Contains(sql.Number);
    }
}
