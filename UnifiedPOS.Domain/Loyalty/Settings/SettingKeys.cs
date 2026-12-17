namespace UnifiedPOS.Domain.Loyalty.Settings;

/// <summary>Decision status of a setting, shown as a badge in the console (docs/02-business-rules.md).</summary>
public enum SettingStatus
{
    Confirmed,
    Assumed,
    Open,
}

public sealed record SettingDefinition(string Key, SettingStatus Status, string Description);

/// <summary>Keys of the <c>program_settings</c> table. Update docs/02-business-rules.md and 08 when one changes.</summary>
public static class SettingKeys
{
    public const string Timezone = "program.timezone";
    public const string EarnPointsPerDollar = "earn.points_per_dollar";
    public const string EarnIncludeTax = "earn.include_tax";
    public const string RedeemPointsPerDollar = "redeem.points_per_dollar";
    public const string RedeemMinPoints = "redeem.min_points";
    public const string RedeemIncrementPoints = "redeem.increment_points";
    public const string ExpiryDays = "expiry.days";
    public const string ExpiryReminderDaysBefore = "expiry.reminder_days_before";
    public const string RaffleFrequency = "raffle.frequency";
    public const string RafflePointsPerEntry = "raffle.points_per_entry";
    public const string RaffleWinnersPerDraw = "raffle.winners_per_draw";
    public const string RafflePrizeCents = "raffle.prize_cents";
    public const string RafflePrizePayout = "raffle.prize_payout";
    public const string PromoPushCooldownHours = "promo.push_cooldown_hours";
    public const string PromoQuietHours = "promo.quiet_hours";
    public const string GeofenceDefaultRadiusM = "geofence.default_radius_m";
    public const string RefundRestoreMinDays = "refund.restore_min_days";

    public static IReadOnlyList<SettingDefinition> All { get; } =
    [
        new(Timezone, SettingStatus.Open, "Time zone for expiry dates, draw dates and quiet hours"),
        new(EarnPointsPerDollar, SettingStatus.Open, "Points earned per $1 of eligible spend"),
        new(EarnIncludeTax, SettingStatus.Assumed, "Whether sales tax counts toward eligible spend"),
        new(RedeemPointsPerDollar, SettingStatus.Confirmed, "Points needed for $1 off"),
        new(RedeemMinPoints, SettingStatus.Assumed, "Minimum points per redemption"),
        new(RedeemIncrementPoints, SettingStatus.Assumed, "Redemption steps"),
        new(ExpiryDays, SettingStatus.Confirmed, "Days until earned points expire"),
        new(ExpiryReminderDaysBefore, SettingStatus.Assumed, "Days before expiry to send a reminder"),
        new(RaffleFrequency, SettingStatus.Open, "monthly or quarterly raffle periods"),
        new(RafflePointsPerEntry, SettingStatus.Assumed, "Expired points per raffle entry"),
        new(RaffleWinnersPerDraw, SettingStatus.Assumed, "Winners per draw"),
        new(RafflePrizeCents, SettingStatus.Confirmed, "Prize per winner in cents (5000 to 10000)"),
        new(RafflePrizePayout, SettingStatus.Open, "points (added to the wallet) or voucher"),
        new(PromoPushCooldownHours, SettingStatus.Assumed, "Minimum hours between promo pushes to one customer"),
        new(PromoQuietHours, SettingStatus.Assumed, "No promo pushes in this local window"),
        new(GeofenceDefaultRadiusM, SettingStatus.Assumed, "Geofence radius around a store, in meters"),
        new(RefundRestoreMinDays, SettingStatus.Assumed, "Minimum remaining life in days for restored points"),
    ];
}
