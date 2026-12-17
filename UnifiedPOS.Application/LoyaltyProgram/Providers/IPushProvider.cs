using Microsoft.Extensions.Logging;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.LoyaltyProgram.Providers;

/// <summary>Delivers an inbox notification as a push message. Vendor SDK calls stay inside the implementation.</summary>
public interface IPushProvider
{
    /// <summary>Returns true when the message was delivered (the notification's <c>PushedAt</c> is then set).</summary>
    Task<bool> SendAsync(LoyaltyMember member, Notification notification, CancellationToken cancellationToken);
}

/// <summary>
/// No device push: the customer app polls the inbox and shows new messages, so a message to an opted-in customer
/// counts as delivered.
/// </summary>
public sealed class InAppOnlyPushProvider(ILogger<InAppOnlyPushProvider> logger) : IPushProvider
{
    public Task<bool> SendAsync(LoyaltyMember member, Notification notification, CancellationToken cancellationToken)
    {
        logger.LogDebug("Notification {NotificationId} ({Type}) delivered in app to customer {CustomerId}",
            notification.Id, notification.Type, member.CustomerId);
        return Task.FromResult(true);
    }
}
