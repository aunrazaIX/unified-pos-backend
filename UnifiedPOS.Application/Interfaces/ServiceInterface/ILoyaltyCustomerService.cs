using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>What a signed-in customer sees about themselves: profile, wallet, activity, raffle and inbox.</summary>
    public interface ILoyaltyCustomerService
    {
        Task<LoyaltyMember> GetAsync(Guid customerId, CancellationToken ct);
        Task<LoyaltyMember> UpdateProfileAsync(Guid customerId, ProfileUpdate update, CancellationToken ct);
        Task<Wallet> GetWalletAsync(Guid customerId, CancellationToken ct);
        Task<Page<ActivityItem>> GetActivityAsync(Guid customerId, int page, int pageSize, CancellationToken ct);
        Task<RaffleOverview> GetRaffleAsync(Guid customerId, CancellationToken ct);
        Task<NotificationPage> GetNotificationsAsync(Guid customerId, int page, int pageSize, CancellationToken ct);
        Task<Notification> MarkNotificationReadAsync(Guid customerId, Guid notificationId, CancellationToken ct);
    }
}
