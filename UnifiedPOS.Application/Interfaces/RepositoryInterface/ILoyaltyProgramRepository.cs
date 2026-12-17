using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface
{
    public interface ILoyaltyProgramRepository
    {
        /// <summary>The stored JSON value of each setting the organization has changed from the default.</summary>
        Task<Dictionary<string, string>> GetSettingValuesAsync(Guid organizationId, CancellationToken ct = default);
        Task<Dictionary<Guid, int>> ExpiredPointsByRaffleAsync(Guid customerId, CancellationToken ct = default);
        Task<List<Raffle>> ListRafflesForOverviewAsync(Guid organizationId, DateOnly today, IReadOnlyCollection<Guid> raffleIds, CancellationToken ct = default);
        Task<List<RaffleWinRow>> ListWinsAsync(Guid customerId, CancellationToken ct = default);
        Task<List<RecentWinnerRow>> ListRecentWinnersAsync(Guid organizationId, int draws, CancellationToken ct = default);

        Task<Raffle?> FindRaffleAsync(Guid organizationId, Guid id, CancellationToken ct = default, bool tracked = true);

        /// <summary>The period containing the date, if one exists.</summary>
        Task<Raffle?> FindRaffleCoveringAsync(Guid organizationId, DateOnly date, CancellationToken ct = default);
        Task<DateOnly?> LatestPeriodEndBeforeAsync(Guid organizationId, DateOnly date, CancellationToken ct = default);
        Task<DateOnly?> EarliestPeriodStartAfterAsync(Guid organizationId, DateOnly date, CancellationToken ct = default);

        /// <summary>Open periods whose last day is before <paramref name="today"/>.</summary>
        Task<List<Raffle>> ListEndedOpenRafflesAsync(Guid organizationId, DateOnly today, CancellationToken ct = default);
        void AddRaffle(Raffle raffle);
        void AddContribution(RaffleContribution contribution);
        void AddWinner(RaffleWinner winner);
        Task<List<Raffle>> ListRafflesAsync(Guid organizationId, CancellationToken ct = default);

        /// <summary>Expired points per raffle and customer, over every period of the organization.</summary>
        Task<List<RafflePoolRow>> ListPoolsAsync(Guid organizationId, CancellationToken ct = default);
        Task<List<RaffleWinnerRow>> ListWinnersAsync(Guid organizationId, CancellationToken ct = default);

        /// <summary>Expired points per customer for one period; with <paramref name="activeOnly"/>, active members only.</summary>
        Task<List<RafflePoolRow>> ListContributionTotalsAsync(Guid raffleId, bool activeOnly, CancellationToken ct = default);

        /// <summary>Promotions of the organization, newest first; with <paramref name="activeAt"/> only those running then (highest priority first).</summary>
        Task<List<Promotion>> ListPromotionsAsync(Guid organizationId, DateTimeOffset? activeAt, Guid? storeId, CancellationToken ct = default);
        Task<Promotion?> FindPromotionAsync(Guid organizationId, Guid id, CancellationToken ct = default, bool tracked = true);
        void AddPromotion(Promotion promotion);
        Task<DateTimeOffset?> LastPromoPushAsync(Guid customerId, CancellationToken ct = default);
    }
}
