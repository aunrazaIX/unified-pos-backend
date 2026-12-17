using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases;

namespace UnifiedPOS.Infrastructure.Repositories
{
    public class LoyaltyProgramRepository(POSContext context) : ILoyaltyProgramRepository
    {
        public Task<Dictionary<string, string>> GetSettingValuesAsync(Guid organizationId, CancellationToken ct = default) =>
            context.Set<ProgramSetting>().AsNoTracking()
                .Where(s => s.OrganizationId == organizationId)
                .ToDictionaryAsync(s => s.Key, s => s.Value, ct);

        public Task<Dictionary<Guid, int>> ExpiredPointsByRaffleAsync(Guid customerId, CancellationToken ct = default) =>
            context.Set<RaffleContribution>().AsNoTracking()
                .Where(c => c.CustomerId == customerId)
                .GroupBy(c => c.RaffleId)
                .Select(g => new { RaffleId = g.Key, Points = g.Sum(c => c.ExpiredPoints) })
                .ToDictionaryAsync(g => g.RaffleId, g => g.Points, ct);

        public Task<List<Raffle>> ListRafflesForOverviewAsync(Guid organizationId, DateOnly today, IReadOnlyCollection<Guid> raffleIds, CancellationToken ct = default) =>
            context.Set<Raffle>().AsNoTracking()
                .Where(r => r.OrganizationId == organizationId
                    && ((r.PeriodStart <= today && r.PeriodEnd >= today) || (r.Status != RaffleStatus.Drawn && raffleIds.Contains(r.Id))))
                .OrderBy(r => r.PeriodStart)
                .ToListAsync(ct);

        public Task<List<RaffleWinRow>> ListWinsAsync(Guid customerId, CancellationToken ct = default) =>
            context.Set<RaffleWinner>().AsNoTracking()
                .Where(w => w.CustomerId == customerId)
                .Join(context.Set<Raffle>(), w => w.RaffleId, r => r.Id, (w, r) => new
                {
                    Winner = w,
                    Raffle = r,
                    Points = context.Set<PointLot>().Where(l => l.Id == w.LotId).Select(l => (int?)l.PointsEarned).FirstOrDefault(),
                })
                .OrderByDescending(x => x.Raffle.PeriodStart)
                .Select(x => new RaffleWinRow(x.Raffle, x.Winner, x.Points))
                .ToListAsync(ct);

        public async Task<List<RecentWinnerRow>> ListRecentWinnersAsync(Guid organizationId, int draws, CancellationToken ct = default)
        {
            var recentRaffleIds = await context.Set<Raffle>().AsNoTracking()
                .Where(r => r.OrganizationId == organizationId && r.Status == RaffleStatus.Drawn)
                .OrderByDescending(r => r.PeriodStart)
                .Take(draws)
                .Select(r => r.Id)
                .ToListAsync(ct);
            return await context.Set<RaffleWinner>().AsNoTracking()
                .Where(w => recentRaffleIds.Contains(w.RaffleId))
                .Join(context.Set<Raffle>(), w => w.RaffleId, r => r.Id, (w, r) => new { Winner = w, Raffle = r })
                .Join(context.Set<LoyaltyMember>(), x => x.Winner.CustomerId, m => m.CustomerId, (x, m) => new
                {
                    x.Raffle.Id,
                    x.Raffle.PeriodStart,
                    x.Raffle.PeriodEnd,
                    x.Raffle.DrawnAt,
                    x.Winner.PrizeCents,
                    WinnerId = x.Winner.Id,
                    m.FirstName,
                    m.LastName,
                })
                .OrderByDescending(x => x.PeriodStart)
                .ThenBy(x => x.WinnerId)
                .Select(x => new RecentWinnerRow(x.Id, x.PeriodStart, x.PeriodEnd, x.DrawnAt, x.PrizeCents, x.FirstName, x.LastName))
                .ToListAsync(ct);
        }

        public Task<Raffle?> FindRaffleAsync(Guid organizationId, Guid id, CancellationToken ct = default, bool tracked = true)
        {
            IQueryable<Raffle> query = context.Set<Raffle>();
            return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Id == id, ct);
        }

        public Task<Raffle?> FindRaffleCoveringAsync(Guid organizationId, DateOnly date, CancellationToken ct = default) =>
            context.Set<Raffle>().FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.PeriodStart <= date && r.PeriodEnd >= date, ct);

        public Task<DateOnly?> LatestPeriodEndBeforeAsync(Guid organizationId, DateOnly date, CancellationToken ct = default) =>
            context.Set<Raffle>().Where(r => r.OrganizationId == organizationId && r.PeriodEnd < date).MaxAsync(r => (DateOnly?)r.PeriodEnd, ct);

        public Task<DateOnly?> EarliestPeriodStartAfterAsync(Guid organizationId, DateOnly date, CancellationToken ct = default) =>
            context.Set<Raffle>().Where(r => r.OrganizationId == organizationId && r.PeriodStart > date).MinAsync(r => (DateOnly?)r.PeriodStart, ct);

        public Task<List<Raffle>> ListEndedOpenRafflesAsync(Guid organizationId, DateOnly today, CancellationToken ct = default) =>
            context.Set<Raffle>().Where(r => r.OrganizationId == organizationId && r.Status == RaffleStatus.Open && r.PeriodEnd < today).ToListAsync(ct);

        public void AddRaffle(Raffle raffle) => context.Set<Raffle>().Add(raffle);

        public void AddContribution(RaffleContribution contribution) => context.Set<RaffleContribution>().Add(contribution);

        public void AddWinner(RaffleWinner winner) => context.Set<RaffleWinner>().Add(winner);

        public Task<List<Raffle>> ListRafflesAsync(Guid organizationId, CancellationToken ct = default) =>
            context.Set<Raffle>().AsNoTracking().Where(r => r.OrganizationId == organizationId).OrderByDescending(r => r.PeriodStart).ToListAsync(ct);

        public Task<List<RafflePoolRow>> ListPoolsAsync(Guid organizationId, CancellationToken ct = default) =>
            context.Set<RaffleContribution>().AsNoTracking()
                .Join(context.Set<Raffle>().Where(r => r.OrganizationId == organizationId), c => c.RaffleId, r => r.Id, (c, _) => c)
                .GroupBy(c => new { c.RaffleId, c.CustomerId })
                .Select(g => new RafflePoolRow(g.Key.RaffleId, g.Key.CustomerId, g.Sum(c => c.ExpiredPoints)))
                .ToListAsync(ct);

        public Task<List<RaffleWinnerRow>> ListWinnersAsync(Guid organizationId, CancellationToken ct = default) =>
            context.Set<RaffleWinner>().AsNoTracking()
                .Join(context.Set<Raffle>().Where(r => r.OrganizationId == organizationId), w => w.RaffleId, r => r.Id, (w, _) => w)
                .Join(context.Set<LoyaltyMember>(), w => w.CustomerId, m => m.CustomerId, (w, m) => new RaffleWinnerRow(w, m))
                .ToListAsync(ct);

        public Task<List<RafflePoolRow>> ListContributionTotalsAsync(Guid raffleId, bool activeOnly, CancellationToken ct = default)
        {
            var contributions = context.Set<RaffleContribution>().AsNoTracking().Where(c => c.RaffleId == raffleId);
            if (activeOnly)
            {
                contributions = contributions.Where(c => context.Set<LoyaltyMember>().Any(m => m.CustomerId == c.CustomerId && m.Status == CustomerStatus.Active));
            }
            return contributions
                .GroupBy(c => c.CustomerId)
                .Select(g => new RafflePoolRow(raffleId, g.Key, g.Sum(c => c.ExpiredPoints)))
                .ToListAsync(ct);
        }

        public Task<List<Promotion>> ListPromotionsAsync(Guid organizationId, DateTimeOffset? activeAt, Guid? storeId, CancellationToken ct = default)
        {
            var promotions = context.Set<Promotion>().AsNoTracking().Include(p => p.Stores).Where(p => p.OrganizationId == organizationId);
            if (activeAt is { } now)
            {
                promotions = promotions.Where(p => p.Active && p.StartsAt <= now && p.EndsAt > now);
            }
            if (storeId is { } store)
            {
                promotions = promotions.Where(p => p.Stores.Any(s => s.StoreId == store));
            }
            return (activeAt is null
                    ? promotions.OrderByDescending(p => p.StartsAt)
                    : promotions.OrderByDescending(p => p.Priority).ThenByDescending(p => p.StartsAt))
                .ToListAsync(ct);
        }

        public Task<Promotion?> FindPromotionAsync(Guid organizationId, Guid id, CancellationToken ct = default, bool tracked = true)
        {
            IQueryable<Promotion> query = context.Set<Promotion>().Include(p => p.Stores);
            return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(p => p.OrganizationId == organizationId && p.Id == id, ct);
        }

        public void AddPromotion(Promotion promotion) => context.Set<Promotion>().Add(promotion);

        public Task<DateTimeOffset?> LastPromoPushAsync(Guid customerId, CancellationToken ct = default) =>
            context.Set<Notification>()
                .Where(n => n.CustomerId == customerId && n.Type == NotificationType.Promo && n.PushedAt != null)
                .MaxAsync(n => n.PushedAt, ct);
    }
}
