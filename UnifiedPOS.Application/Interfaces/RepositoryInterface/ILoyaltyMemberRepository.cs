using System.Linq.Expressions;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.RepositoryInterface
{
    public interface ILoyaltyMemberRepository
    {
        Task<LoyaltyMember?> FindMemberAsync(Expression<Func<LoyaltyMember, bool>> filter, CancellationToken ct = default, bool tracked = true);
        /// <summary>Organizations that have loyalty members, for the scheduled jobs.</summary>
        Task<List<Guid>> ListOrganizationIdsAsync(CancellationToken ct = default);
        Task<List<LoyaltyMember>> ListMembersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken ct = default);
        Task<bool> AnyMembersAsync(Expression<Func<LoyaltyMember, bool>> filter, CancellationToken ct = default);
        void AddMember(LoyaltyMember member);
        Task<OtpChallenge?> FindLatestChallengeAsync(Guid organizationId, string phoneE164, OtpPurpose purpose, CancellationToken ct = default);
        void AddChallenge(OtpChallenge challenge);
        Task<List<Notification>> ListNotificationsAsync(Guid customerId, int skip, int take, CancellationToken ct = default);
        Task<int> CountUnreadNotificationsAsync(Guid customerId, CancellationToken ct = default);
        Task<Notification?> FindNotificationAsync(Guid id, Guid customerId, CancellationToken ct = default);
        void AddNotification(Notification notification);
    }
}
