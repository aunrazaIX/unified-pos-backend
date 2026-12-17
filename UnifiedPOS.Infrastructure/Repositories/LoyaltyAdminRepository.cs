using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Infrastructure.Repositories
{
    public class LoyaltyAdminRepository(POSContext context) : ILoyaltyAdminRepository
    {
        public Task<Dictionary<string, ProgramSetting>> ListSettingsAsync(Guid organizationId, CancellationToken ct = default) =>
            context.Set<ProgramSetting>().Where(s => s.OrganizationId == organizationId).ToDictionaryAsync(s => s.Key, ct);

        public void AddSetting(ProgramSetting setting) => context.Set<ProgramSetting>().Add(setting);

        // The organization and store filters and the ordering are applied to the location before it becomes a StoreRow:
        // EF can't translate filters on members of a constructed record.
        private IQueryable<StoreRow> StoreRows(Guid organizationId, Guid? locationId) =>
            from l in context.Set<Location>().AsNoTracking()
            where l.OrganizationId == organizationId && (locationId == null || l.Id == locationId)
            orderby l.Name
            join p in context.Set<LoyaltyStoreProfile>().AsNoTracking() on l.Id equals p.LocationId into profiles
            from p in profiles.DefaultIfEmpty()
            select new StoreRow(l.Id, l.Name, l.Address, l.Region, l.Latitude, l.Longitude, l.IsActive,
                p == null ? null : p.Code, p == null ? null : p.GeofenceRadiusM, p != null && p.IsPilot);

        public Task<List<StoreRow>> ListStoresAsync(Guid organizationId, CancellationToken ct = default) =>
            StoreRows(organizationId, null).ToListAsync(ct);

        public Task<StoreRow?> FindStoreAsync(Guid organizationId, Guid locationId, CancellationToken ct = default) =>
            StoreRows(organizationId, locationId).FirstOrDefaultAsync(ct);

        public Task<List<StoreRow>> ListStoresByIdsAsync(Guid organizationId, IReadOnlyCollection<Guid> locationIds, CancellationToken ct = default) =>
            (from l in context.Set<Location>().AsNoTracking()
             where l.OrganizationId == organizationId && locationIds.Contains(l.Id)
             join p in context.Set<LoyaltyStoreProfile>().AsNoTracking() on l.Id equals p.LocationId into profiles
             from p in profiles.DefaultIfEmpty()
             select new StoreRow(l.Id, l.Name, l.Address, l.Region, l.Latitude, l.Longitude, l.IsActive,
                 p == null ? null : p.Code, p == null ? null : p.GeofenceRadiusM, p != null && p.IsPilot)).ToListAsync(ct);

        public Task<LoyaltyStoreProfile?> FindStoreProfileAsync(Guid organizationId, Guid locationId, CancellationToken ct = default) =>
            context.Set<LoyaltyStoreProfile>().FirstOrDefaultAsync(p => p.OrganizationId == organizationId && p.LocationId == locationId, ct);

        public Task<bool> StoreCodeTakenAsync(Guid organizationId, string code, Guid exceptLocationId, CancellationToken ct = default) =>
            context.Set<LoyaltyStoreProfile>().AnyAsync(p => p.OrganizationId == organizationId && p.Code == code && p.LocationId != exceptLocationId, ct);

        public void AddStoreProfile(LoyaltyStoreProfile profile) => context.Set<LoyaltyStoreProfile>().Add(profile);

        public Task<List<AdminCustomerRow>> SearchMembersAsync(Guid organizationId, MemberSearch search, int skip, int take, CancellationToken ct = default)
        {
            var members = context.Set<LoyaltyMember>().AsNoTracking().Where(m => m.OrganizationId == organizationId);
            if (search.Text is { } text)
            {
                var code = search.MemberCode;
                var phone = search.PhoneE164;
                var digits = search.PhoneDigits;
                members = members.Where(m =>
                    m.MemberCode == code
                    || m.PhoneE164 == phone
                    // A typed number fragment such as "0123" or "555-0123" matches the end of the phone.
                    || (digits != null && m.PhoneE164.EndsWith(digits))
                    || m.Email.Contains(text)
                    || (m.FirstName != null && m.FirstName.Contains(text))
                    || (m.LastName != null && m.LastName.Contains(text)));
            }
            return members
                .OrderByDescending(m => m.CreatedAt)
                .ThenBy(m => m.CustomerId)
                .Skip(skip)
                .Take(take)
                .Select(m => new AdminCustomerRow(m, context.Set<LedgerEntry>().Where(e => e.CustomerId == m.CustomerId).Sum(e => (int?)e.Points) ?? 0))
                .ToListAsync(ct);
        }

        public Task<List<PointLot>> ListLotsAsync(Guid customerId, CancellationToken ct = default) =>
            context.Set<PointLot>().AsNoTracking().Where(l => l.CustomerId == customerId).OrderByDescending(l => l.EarnedAt).ToListAsync(ct);

        public Task<List<LedgerEntry>> ListRecentEntriesAsync(Guid customerId, int take, CancellationToken ct = default) =>
            context.Set<LedgerEntry>().AsNoTracking().Where(e => e.CustomerId == customerId)
                .OrderByDescending(e => e.CreatedAt).Take(take).ToListAsync(ct);

        public Task<RefundException?> FindRefundExceptionAsync(Guid organizationId, Guid id, CancellationToken ct = default, bool tracked = true)
        {
            IQueryable<RefundException> query = context.Set<RefundException>();
            return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Id == id, ct);
        }

        public void AddRefundException(RefundException exception) => context.Set<RefundException>().Add(exception);

        // Filtered and ordered on the joined row, and only then turned into the summary: EF can't translate
        // filters or ordering on members of a constructed record.
        private IQueryable<RefundWithSale> RefundsWithSales(Guid organizationId) =>
            context.Set<RefundException>().AsNoTracking()
                .Where(r => r.OrganizationId == organizationId)
                .Join(context.Set<LoyaltyTransaction>(), r => r.TransactionId, t => t.Id,
                    (r, t) => new RefundWithSale { Exception = r, StoreId = t.StoreId, PosRef = t.PosRef, CustomerId = t.CustomerId!.Value });

        public async Task<List<RefundExceptionSummary>> ListRefundExceptionsAsync(Guid organizationId, RefundExceptionStatus? status, Guid? storeId, CancellationToken ct = default) =>
            (await RefundsWithSales(organizationId)
                .Where(x => (status == null || x.Exception.Status == status) && (storeId == null || x.StoreId == storeId))
                .OrderByDescending(x => x.Exception.LoggedAt)
                .ToListAsync(ct))
            .Select(x => x.ToSummary()).ToList();

        public async Task<RefundExceptionSummary?> FindRefundExceptionSummaryAsync(Guid organizationId, Guid id, CancellationToken ct = default) =>
            (await RefundsWithSales(organizationId).Where(x => x.Exception.Id == id).FirstOrDefaultAsync(ct))?.ToSummary();

        private sealed class RefundWithSale
        {
            public required RefundException Exception { get; init; }
            public Guid StoreId { get; init; }
            public required string PosRef { get; init; }
            public Guid CustomerId { get; init; }

            public RefundExceptionSummary ToSummary() => new(Exception, StoreId, PosRef, CustomerId);
        }

        public Task<long> SumActiveRefundCentsAsync(Guid transactionId, CancellationToken ct = default) =>
            context.Set<RefundException>()
                .Where(r => r.TransactionId == transactionId && r.Status != RefundExceptionStatus.Rejected)
                .SumAsync(r => r.RefundCents, ct);

        public async Task<ApprovedRefundPoints> SumApprovedRefundPointsAsync(Guid transactionId, CancellationToken ct = default)
        {
            var approved = await context.Set<RefundException>()
                .Where(r => r.TransactionId == transactionId && r.Status == RefundExceptionStatus.Approved)
                .GroupBy(_ => 1)
                .Select(g => new ApprovedRefundPoints(g.Sum(r => r.FinalReversePoints ?? 0), g.Sum(r => r.FinalRestorePoints ?? 0)))
                .FirstOrDefaultAsync(ct);
            return approved ?? new ApprovedRefundPoints(0, 0);
        }

        public Task<DateTimeOffset?> EarliestRedeemedExpiryAsync(Guid transactionId, CancellationToken ct = default) =>
            context.Set<LedgerEntry>()
                .Where(e => e.TransactionId == transactionId && e.EntryType == LedgerEntryType.Redeem)
                .Join(context.Set<PointLot>(), e => e.LotId, l => l.Id, (_, l) => (DateTimeOffset?)l.ExpiresAt)
                .MinAsync(ct);

        public async Task<ReportFigures> GetReportFiguresAsync(Guid organizationId, DateTimeOffset start, DateTimeOffset end, Guid? storeId, CancellationToken ct = default)
        {
            var members = context.Set<LoyaltyMember>().Where(m => m.OrganizationId == organizationId);
            var memberCount = await members.CountAsync(m => m.CreatedAt < end, ct);
            var newMembers = await members.CountAsync(m => m.CreatedAt >= start && m.CreatedAt < end, ct);

            var sales = context.Set<LoyaltyTransaction>().Where(t =>
                t.OrganizationId == organizationId && t.Status == TransactionStatus.Completed
                && t.OccurredAt >= start && t.OccurredAt < end && (storeId == null || t.StoreId == storeId));
            var saleCount = await sales.CountAsync(ct);
            var memberSales = await sales.CountAsync(t => t.CustomerId != null, ct);
            var netPaid = await sales.SumAsync(t => (long?)t.NetPaidCents, ct) ?? 0;
            var activeMembers = await sales.Where(t => t.CustomerId != null).Select(t => t.CustomerId).Distinct().CountAsync(ct);

            var allEntries = from e in context.Set<LedgerEntry>()
                             join m in members on e.CustomerId equals m.CustomerId
                             select e;
            var entries = allEntries.Where(e => e.CreatedAt >= start && e.CreatedAt < end);
            var saleEntries = storeId is null
                ? entries
                : entries.Where(e => context.Set<LoyaltyTransaction>().Any(t => t.Id == e.TransactionId && t.StoreId == storeId));
            // Issued: earned on sales, plus raffle prizes and admin additions program-wide. Reversals are corrections.
            var issued = await saleEntries.Where(e => e.EntryType == LedgerEntryType.Earn).SumAsync(e => (long?)e.Points, ct) ?? 0;
            if (storeId is null)
            {
                issued += await entries
                    .Where(e => e.EntryType == LedgerEntryType.RafflePrize || (e.EntryType == LedgerEntryType.Adjust && e.Points > 0))
                    .SumAsync(e => (long?)e.Points, ct) ?? 0;
            }
            var redeemed = -(await saleEntries.Where(e => e.EntryType == LedgerEntryType.Redeem).SumAsync(e => (long?)e.Points, ct) ?? 0);
            var expired = -(await entries.Where(e => e.EntryType == LedgerEntryType.Expire).SumAsync(e => (long?)e.Points, ct) ?? 0);
            var outstanding = await allEntries.SumAsync(e => (long?)e.Points, ct) ?? 0;

            // Promo messages carry their store id in the data JSON.
            var storeText = storeId?.ToString();
            var promoPushes = await (from n in context.Set<Notification>()
                                     join m in members on n.CustomerId equals m.CustomerId
                                     where n.Type == NotificationType.Promo && n.PushedAt >= start && n.PushedAt < end
                                         && (storeText == null || n.Data.Contains(storeText))
                                     select n).CountAsync(ct);

            return new ReportFigures(memberCount, newMembers, activeMembers, saleCount, memberSales, netPaid,
                issued, redeemed, expired, outstanding, promoPushes);
        }
    }
}
