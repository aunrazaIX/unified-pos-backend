using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Infrastructure.Repositories
{
    public class LoyaltyPointsRepository(POSContext context) : ILoyaltyPointsRepository
    {
        public Task<List<PointLot>> ListSpendableLotsAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default, bool tracked = true)
        {
            IQueryable<PointLot> query = context.Set<PointLot>();
            return (tracked ? query : query.AsNoTracking())
                .Where(l => l.CustomerId == customerId && l.Status == PointLotStatus.Active && l.ExpiresAt >= now)
                .ToListAsync(ct);
        }

        public Task<int> SumSpendablePointsAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default) =>
            context.Set<PointLot>()
                .Where(l => l.CustomerId == customerId && l.Status == PointLotStatus.Active && l.ExpiresAt >= now)
                .SumAsync(l => l.PointsRemaining, ct);

        public Task<int> SumLedgerBalanceAsync(Guid customerId, CancellationToken ct = default) =>
            context.Set<LedgerEntry>().Where(e => e.CustomerId == customerId).SumAsync(e => e.Points, ct);

        public void AddLot(PointLot lot) => context.Set<PointLot>().Add(lot);

        public void AddLedgerEntry(LedgerEntry entry) => context.Set<LedgerEntry>().Add(entry);

        public Task<List<LedgerActivityRow>> PageActivityAsync(Guid customerId, int skip, int take, CancellationToken ct = default) =>
            context.Set<LedgerEntry>().AsNoTracking()
                .Where(e => e.CustomerId == customerId)
                .GroupBy(e => new
                {
                    e.EntryType,
                    e.TransactionId,
                    e.RaffleId,
                    e.RefundExceptionId,
                    Credit = e.Points > 0,
                    // Entries with no event (expiry, adjustments) are one line each.
                    Own = e.TransactionId == null && e.RaffleId == null && e.RefundExceptionId == null ? e.Id : Guid.Empty,
                })
                .Select(g => new
                {
                    g.Key.EntryType,
                    g.Key.TransactionId,
                    g.Key.RaffleId,
                    g.Key.RefundExceptionId,
                    g.Key.Credit,
                    g.Key.Own,
                    Points = g.Sum(e => e.Points),
                    At = g.Max(e => e.CreatedAt),
                })
                .OrderByDescending(g => g.At)
                .ThenBy(g => g.EntryType)
                .Skip(skip)
                .Take(take)
                .Select(g => new LedgerActivityRow(g.EntryType, g.TransactionId, g.RaffleId, g.RefundExceptionId, g.Credit, g.Own, g.Points, g.At))
                .ToListAsync(ct);

        public Task<Dictionary<Guid, string>> StoreNamesByTransactionAsync(IReadOnlyCollection<Guid> transactionIds, CancellationToken ct = default) =>
            context.Set<LoyaltyTransaction>().AsNoTracking()
                .Where(t => transactionIds.Contains(t.Id))
                .Join(context.Set<Location>(), t => t.StoreId, s => s.Id, (t, s) => new { t.Id, s.Name })
                .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        public async Task<List<InvariantViolation>> FindInvariantViolationsAsync(Guid organizationId, Guid? customerId, CancellationToken ct = default)
        {
            var members = context.Set<LoyaltyMember>().Where(m => m.OrganizationId == organizationId).Select(m => m.CustomerId);
            var lots = context.Set<PointLot>().AsNoTracking().Where(l => members.Contains(l.CustomerId) && (customerId == null || l.CustomerId == customerId));
            var entries = context.Set<LedgerEntry>().AsNoTracking().Where(e => members.Contains(e.CustomerId) && (customerId == null || e.CustomerId == customerId));
            var violations = new List<InvariantViolation>();

            var lotMismatches = await lots
                .Select(l => new
                {
                    l.Id,
                    l.CustomerId,
                    l.PointsRemaining,
                    l.PointsEarned,
                    l.Status,
                    Ledger = entries.Where(e => e.LotId == l.Id).Sum(e => (int?)e.Points) ?? 0,
                })
                .Where(l => l.Ledger != l.PointsRemaining
                    || l.PointsRemaining < 0
                    || l.PointsRemaining > l.PointsEarned
                    || (l.Status == PointLotStatus.Active && l.PointsRemaining == 0)
                    || (l.Status != PointLotStatus.Active && l.PointsRemaining != 0))
                .ToListAsync(ct);
            violations.AddRange(lotMismatches.Select(l => new InvariantViolation(l.CustomerId, l.Id,
                $"Lot holds {l.PointsRemaining} of {l.PointsEarned} points ({l.Status}) but its entries sum to {l.Ledger}.")));

            var balances = await entries.GroupBy(e => e.CustomerId)
                .Select(g => new { CustomerId = g.Key, Points = g.Sum(e => e.Points) })
                .ToDictionaryAsync(b => b.CustomerId, b => b.Points, ct);
            var lotTotals = await lots.Where(l => l.Status == PointLotStatus.Active).GroupBy(l => l.CustomerId)
                .Select(g => new { CustomerId = g.Key, Points = g.Sum(l => l.PointsRemaining) })
                .ToDictionaryAsync(b => b.CustomerId, b => b.Points, ct);
            foreach (var id in balances.Keys.Union(lotTotals.Keys))
            {
                var balance = balances.GetValueOrDefault(id);
                var inLots = lotTotals.GetValueOrDefault(id);
                if (balance != inLots || balance < 0)
                {
                    violations.Add(new InvariantViolation(id, null, $"Balance {balance} doesn't match {inLots} points in active lots, or is negative."));
                }
            }
            return violations;
        }

        public Task<List<Guid>> ListCustomersWithDueLotsAsync(Guid organizationId, DateTimeOffset now, CancellationToken ct = default) =>
            (from l in context.Set<PointLot>().AsNoTracking()
             join m in context.Set<LoyaltyMember>() on l.CustomerId equals m.CustomerId
             where m.OrganizationId == organizationId && l.Status == PointLotStatus.Active && l.ExpiresAt < now
             select l.CustomerId).Distinct().ToListAsync(ct);

        public Task<List<PointLot>> ListDueLotsAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default) =>
            context.Set<PointLot>()
                .Where(l => l.CustomerId == customerId && l.Status == PointLotStatus.Active && l.ExpiresAt < now)
                .OrderBy(l => l.ExpiresAt)
                .ToListAsync(ct);

        public Task<List<PointLot>> ListReminderLotsAsync(Guid organizationId, DateTimeOffset now, DateTimeOffset cutoff, CancellationToken ct = default) =>
            (from l in context.Set<PointLot>()
             join m in context.Set<LoyaltyMember>() on l.CustomerId equals m.CustomerId
             where m.OrganizationId == organizationId && l.Status == PointLotStatus.Active && l.RemindedAt == null
                 && l.ExpiresAt >= now && l.ExpiresAt <= cutoff
             select l).ToListAsync(ct);
    }
}
