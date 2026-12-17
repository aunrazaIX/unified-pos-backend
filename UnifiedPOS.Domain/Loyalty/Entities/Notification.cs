namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum NotificationType
{
    PointsEarned,
    PointsRedeemed,
    ExpiryReminder,
    PointsExpired,
    Promo,
    RaffleWin,
}

/// <summary>In-app inbox message; also the push log (<see cref="PushedAt"/>).</summary>
public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public NotificationType Type { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }

    /// <summary>JSON object with ids the app can link to.</summary>
    public string Data { get; set; } = "{}";

    public DateTimeOffset? PushedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
