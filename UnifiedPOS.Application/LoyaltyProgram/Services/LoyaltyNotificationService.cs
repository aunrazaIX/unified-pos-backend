using System.Text.Json;
using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.LoyaltyProgram.Providers;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// Adds in-app inbox messages in the caller's unit of work, so a message exists only if its business event was saved.
/// After the caller commits, <see cref="PushPendingAsync"/> also sends them by push to opted-in customers.
/// </summary>
public sealed class LoyaltyNotificationService(
    IUnitOfWork uow,
    IPushProvider push,
    TimeProvider clock,
    ILogger<LoyaltyNotificationService> logger)
{
    private static readonly JsonSerializerOptions _dataJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly List<Notification> pending = [];

    public Notification Add(Guid customerId, NotificationType type, string title, string body, object? data = null)
    {
        var notification = new Notification
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            Type = type,
            Title = title,
            Body = body,
            Data = JsonSerializer.Serialize(data ?? new { }, _dataJson),
            CreatedAt = clock.GetUtcNow(),
        };
        uow.LoyaltyMemberRepository.AddNotification(notification);
        pending.Add(notification);
        return notification;
    }

    /// <summary>
    /// Pushes the messages added in this scope; call it only after their business event was committed. Opted-out
    /// customers keep the message in their inbox only. A failing push never fails the sale that caused it.
    /// Returns the number pushed.
    /// </summary>
    public async Task<int> PushPendingAsync(CancellationToken ct)
    {
        var committed = pending.ToList();
        pending.Clear();
        if (committed.Count == 0)
        {
            return 0;
        }

        var members = (await uow.LoyaltyMemberRepository.ListMembersAsync(committed.Select(n => n.CustomerId).Distinct().ToList(), ct))
            .ToDictionary(m => m.CustomerId);
        var delivered = new List<Notification>();
        foreach (var notification in committed)
        {
            if (!members.TryGetValue(notification.CustomerId, out var member) || !member.PushOptIn)
            {
                continue;
            }
            try
            {
                if (await push.SendAsync(member, notification, ct))
                {
                    delivered.Add(notification);
                }
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                logger.LogWarning(failure, "Push of notification {NotificationId} to customer {CustomerId} failed; it stays in the inbox",
                    notification.Id, notification.CustomerId);
            }
        }

        if (delivered.Count > 0)
        {
            await uow.ExecuteAsync(async () =>
            {
                foreach (var sent in delivered)
                {
                    var stored = await uow.LoyaltyMemberRepository.FindNotificationAsync(sent.Id, sent.CustomerId, ct);
                    stored?.PushedAt = clock.GetUtcNow();
                }
                return delivered.Count;
            }, ct);
        }
        logger.LogInformation("Pushed {Pushed} of {Count} new notifications (the others stay in the inbox only)", delivered.Count, committed.Count);
        return delivered.Count;
    }
}
