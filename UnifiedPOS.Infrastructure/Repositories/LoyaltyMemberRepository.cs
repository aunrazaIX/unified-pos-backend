using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases;

namespace UnifiedPOS.Infrastructure.Repositories
{
    public class LoyaltyMemberRepository(POSContext context) : ILoyaltyMemberRepository
    {
        public Task<LoyaltyMember?> FindMemberAsync(Expression<Func<LoyaltyMember, bool>> filter, CancellationToken ct = default, bool tracked = true)
        {
            IQueryable<LoyaltyMember> query = context.Set<LoyaltyMember>();
            return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(filter, ct);
        }

        public Task<List<Guid>> ListOrganizationIdsAsync(CancellationToken ct = default) =>
            context.Set<LoyaltyMember>().AsNoTracking().Select(m => m.OrganizationId).Distinct().ToListAsync(ct);

        public Task<List<LoyaltyMember>> ListMembersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken ct = default) =>
            context.Set<LoyaltyMember>().AsNoTracking().Where(m => customerIds.Contains(m.CustomerId)).ToListAsync(ct);

        public Task<bool> AnyMembersAsync(Expression<Func<LoyaltyMember, bool>> filter, CancellationToken ct = default) =>
            context.Set<LoyaltyMember>().AnyAsync(filter, ct);

        public void AddMember(LoyaltyMember member) => context.Set<LoyaltyMember>().Add(member);

        public Task<OtpChallenge?> FindLatestChallengeAsync(Guid organizationId, string phoneE164, OtpPurpose purpose, CancellationToken ct = default) =>
            context.Set<OtpChallenge>()
                .Where(c => c.OrganizationId == organizationId && c.PhoneE164 == phoneE164 && c.Purpose == purpose)
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefaultAsync(ct);

        public void AddChallenge(OtpChallenge challenge) => context.Set<OtpChallenge>().Add(challenge);

        public Task<List<Notification>> ListNotificationsAsync(Guid customerId, int skip, int take, CancellationToken ct = default) =>
            context.Set<Notification>().AsNoTracking()
                .Where(n => n.CustomerId == customerId)
                .OrderByDescending(n => n.CreatedAt)
                .ThenByDescending(n => n.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync(ct);

        public Task<int> CountUnreadNotificationsAsync(Guid customerId, CancellationToken ct = default) =>
            context.Set<Notification>().CountAsync(n => n.CustomerId == customerId && n.ReadAt == null, ct);

        public Task<Notification?> FindNotificationAsync(Guid id, Guid customerId, CancellationToken ct = default) =>
            context.Set<Notification>().FirstOrDefaultAsync(n => n.Id == id && n.CustomerId == customerId, ct);

        public void AddNotification(Notification notification) => context.Set<Notification>().Add(notification);
    }
}
