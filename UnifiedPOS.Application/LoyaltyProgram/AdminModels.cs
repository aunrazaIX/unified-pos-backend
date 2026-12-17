using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Application.LoyaltyProgram;

/// <param name="Value">The JSON value in effect (the stored one, or the default).</param>
/// <param name="UpdatedAt">When the stored value last changed; null while the default applies.</param>
public sealed record SettingValue(SettingDefinition Definition, string Value, string DefaultValue, DateTimeOffset? UpdatedAt);

/// <summary>A POS store (<c>Location</c>) with its loyalty profile; the profile is null until the store is set up for loyalty.</summary>
public sealed record StoreRow(
    Guid Id, string Name, string Address, string Region, decimal? Latitude, decimal? Longitude, bool Active,
    string? Code, int? GeofenceRadiusM, bool IsPilot);

/// <param name="GeofenceRadiusM">The store's own radius, or <c>geofence.default_radius_m</c>.</param>
public sealed record StoreView(StoreRow Store, int GeofenceRadiusM);

/// <summary>The loyalty-only attributes of a store; name, address and coordinates are maintained on the POS location.</summary>
public sealed record StoreProfileInput(string Code, int? GeofenceRadiusM, bool IsPilot);

/// <summary>What an admin types into the customer search; only the parts that apply are set.</summary>
public sealed record MemberSearch(string? Text, string? MemberCode, string? PhoneE164, string? PhoneDigits);

/// <param name="Balance">The ledger sum (staff view).</param>
public sealed record AdminCustomerRow(LoyaltyMember Member, int Balance);

/// <param name="Wallet">What the customer sees (spendable points).</param>
/// <param name="LedgerBalance">The ledger sum; more than the wallet while points past expiry wait for the expiry job.</param>
public sealed record AdminCustomerDetail(
    LoyaltyMember Member, Wallet Wallet, int LedgerBalance, IReadOnlyList<PointLot> Lots, IReadOnlyList<LedgerEntry> RecentEntries);

public sealed record AdjustmentResult(int Points, int BalanceBefore, int BalanceAfter);

public sealed record RefundExceptionSummary(RefundException Exception, Guid StoreId, string PosRef, Guid CustomerId);

/// <summary>Points reversed and restored by the refund exceptions already approved on one sale.</summary>
public sealed record ApprovedRefundPoints(int Reversed, int Restored);

/// <summary>The counts and sums of a report period, as the database gives them.</summary>
public sealed record ReportFigures(
    int Members, int NewMembers, int ActiveMembers, int Sales, int MemberSales, long NetPaidCents,
    long PointsIssued, long PointsRedeemed, long PointsExpired, long OutstandingPoints, int PromoPushes);

/// <summary>
/// Program figures for a range of local dates. With a store, the sales figures (sales, active members, points
/// issued and redeemed on sales, promo pushes) are for that store; member counts, expiry and the outstanding
/// balance are program-wide because points are not tied to a store.
/// </summary>
public sealed record ReportSummary(
    DateOnly From, DateOnly To, Guid? StoreId, ReportFigures Figures, long OutstandingLiabilityCents);

public sealed record RafflePoolRow(Guid RaffleId, Guid CustomerId, int Points);

public sealed record RaffleWinnerRow(RaffleWinner Winner, LoyaltyMember Member);

public sealed record RaffleWinnerSummary(RaffleWinner Winner, string MemberCode, string DisplayName);

/// <param name="Entries">Entries at the period's points per entry (BR-F03), summed over participants.</param>
public sealed record RaffleSummary(
    Raffle Raffle, int Participants, int ExpiredPoints, int Entries, IReadOnlyList<RaffleWinnerSummary> Winners);

/// <summary>One member's part of a period: expired points credited to it and the entries they give (BR-F03).</summary>
/// <param name="InDraw">Has a chance in the draw: at least one entry (BR-F03) and an active account now (BR-F04).</param>
public sealed record RaffleEntrySummary(LoyaltyMember Member, int ExpiredPoints, int Entries, bool InDraw);

public sealed record RollPeriodsResult(int Closed, Raffle Current);

public sealed record ExpiryRunResult(int Customers, int Lots, int Points);

public sealed record ReminderRunResult(int Customers, int Lots);

public sealed record PromotionInput(
    string Title, string Description, string? ImageUrl, string? ModisoftPromoRef, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt, int Priority, bool Active, IReadOnlyList<Guid> StoreIds);

/// <param name="Notification">The promo message, when one was pushed.</param>
public sealed record GeofenceResult(UnifiedPOS.Domain.Loyalty.Rules.PromoPushDecision Decision, Notification? Notification);

/// <param name="Expiry">Set for <c>expire_points</c>.</param>
/// <param name="Reminders">Set for <c>send_expiry_reminders</c>.</param>
/// <param name="Raffles">Set for <c>close_raffle_periods</c>.</param>
public sealed record JobRunResult(
    string Name, DateTimeOffset RanAt, ExpiryRunResult? Expiry, ReminderRunResult? Reminders, RollPeriodsResult? Raffles);

/// <summary>Names of the daily jobs, as used by the scheduler and <c>POST /admin/jobs/{name}/run</c>.</summary>
public static class JobNames
{
    public const string ExpirePoints = "expire_points";
    public const string CloseRafflePeriods = "close_raffle_periods";
    public const string SendExpiryReminders = "send_expiry_reminders";

    /// <summary>In their daily order (local time: 02:00, 02:30, 10:00).</summary>
    public static IReadOnlyList<string> Daily { get; } = [ExpirePoints, CloseRafflePeriods, SendExpiryReminders];
}
