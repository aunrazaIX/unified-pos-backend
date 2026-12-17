using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <summary>A promotion running now at the store the customer entered.</summary>
public sealed record PromoCandidate(Guid PromotionId, int Priority, DateTimeOffset StartsAt);

public enum PromoPushOutcome
{
    Sent,
    NoActivePromotion,
    PushOptOut,
    Cooldown,
    QuietHours,
}

/// <param name="PromotionId">The promotion to push or, when not pushed, the one the app's Offers tab leads with.</param>
public sealed record PromoPushDecision(PromoPushOutcome Outcome, Guid? PromotionId)
{
    public bool Push => Outcome == PromoPushOutcome.Sent;
}

/// <summary>Whether a member entering a store geofence gets a promo push (BR-M02, BR-M03).</summary>
public static class PromoPushRules
{
    /// <summary>BR-M03: the highest priority, then the newest (latest start), then the lowest id for a stable pick.</summary>
    public static PromoCandidate? Pick(IEnumerable<PromoCandidate> activePromotions) =>
        activePromotions
            .OrderByDescending(p => p.Priority)
            .ThenByDescending(p => p.StartsAt)
            .ThenBy(p => p.PromotionId)
            .FirstOrDefault();

    /// <summary>
    /// BR-M02: push once if the customer opted in to push, the store has an active promotion, the cooldown since
    /// their last promo push has passed and it is outside quiet hours (local time). Otherwise the offer only shows
    /// in the app.
    /// </summary>
    /// <param name="lastPromoPushAt">When this customer last received a promo push, if ever.</param>
    public static PromoPushDecision Decide(
        bool pushOptIn,
        IEnumerable<PromoCandidate> activePromotions,
        DateTimeOffset? lastPromoPushAt,
        DateTimeOffset now,
        ProgramSettingsSnapshot settings)
    {
        var promotion = Pick(activePromotions);
        if (promotion is null)
        {
            return new(PromoPushOutcome.NoActivePromotion, null);
        }
        if (!pushOptIn)
        {
            return new(PromoPushOutcome.PushOptOut, promotion.PromotionId);
        }
        if (lastPromoPushAt is { } last && now - last < TimeSpan.FromHours(settings.PromoPushCooldownHours))
        {
            return new(PromoPushOutcome.Cooldown, promotion.PromotionId);
        }
        var localTime = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, settings.TimeZone).DateTime);
        if (settings.PromoQuietHours.Contains(localTime))
        {
            return new(PromoPushOutcome.QuietHours, promotion.PromotionId);
        }
        return new(PromoPushOutcome.Sent, promotion.PromotionId);
    }
}
