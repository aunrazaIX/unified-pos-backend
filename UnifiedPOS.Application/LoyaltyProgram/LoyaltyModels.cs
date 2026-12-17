using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.LoyaltyProgram;

public sealed record RegistrationInput(string Email, string Phone, string? FirstName, string? LastName);

/// <param name="Code">The code itself, only from the mock provider outside production (BR-R03).</param>
public sealed record OtpStarted(string PhoneE164, DateTimeOffset ExpiresAt, DateTimeOffset ResendAt, string? Code);

/// <summary>Profile fields a customer may change. Null leaves a field as it is; an empty name clears it.</summary>
public sealed record ProfileUpdate(string? FirstName, string? LastName, bool? PushOptIn, bool? LocationOptIn, string? PushToken);

public sealed record NextExpiry(int Points, DateOnly Date);

/// <param name="Balance">
/// Spendable points: active points not yet past their expiry. Points past expiry that the daily job hasn't expired
/// yet are not counted (they can't be used), so this can be less than the ledger sum for up to a day.
/// </param>
public sealed record Wallet(int Balance, long BalanceValueCents, string MemberCode, NextExpiry? NextExpiry);

/// <param name="Id">Stable key for one line of activity (several ledger entries can make one line).</param>
public sealed record ActivityItem(
    string Id, LedgerEntryType Type, int Points, string Description, string? StoreName, DateTimeOffset OccurredAt);

public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, bool HasMore);

public sealed record RafflePeriodView(Raffle Raffle, int MyExpiredPoints, int MyEntries);

/// <param name="Points">Points added to the wallet when the prize was paid as points.</param>
public sealed record RaffleWin(Raffle Raffle, RaffleWinner Winner, int? Points);

/// <summary>Another member's win, with only what any member may see: no customer id, voucher code or contact details.</summary>
/// <param name="PublicName">First name and last initial ("Aisha R.").</param>
public sealed record RecentWinner(
    Guid RaffleId, DateOnly PeriodStart, DateOnly PeriodEnd, string PublicName, long PrizeCents, DateTimeOffset? DrawnAt);

/// <param name="PointsPerEntry">The current period's points per entry; the setting if no period is open yet.</param>
/// <param name="RecentWinners">Winners of the latest drawn periods, any member's, newest first.</param>
public sealed record RaffleOverview(
    RafflePeriodView? Current,
    IReadOnlyList<RafflePeriodView> AwaitingDraw,
    IReadOnlyList<RaffleWin> PastWins,
    IReadOnlyList<RecentWinner> RecentWinners,
    int PointsPerEntry);

public sealed record NotificationPage(Page<Notification> Page, int UnreadCount);

/// <summary>One ledger line of a customer, grouped by the event that caused it.</summary>
public sealed record LedgerActivityRow(
    LedgerEntryType EntryType,
    Guid? TransactionId,
    Guid? RaffleId,
    Guid? RefundExceptionId,
    bool Credit,
    Guid Own,
    int Points,
    DateTimeOffset At);

public sealed record RaffleWinRow(Raffle Raffle, RaffleWinner Winner, int? Points);

public sealed record RecentWinnerRow(
    Guid RaffleId, DateOnly PeriodStart, DateOnly PeriodEnd, DateTimeOffset? DrawnAt, long PrizeCents, string? FirstName, string? LastName);

/// <summary>A broken ledger invariant. Ids only, no personal data.</summary>
public sealed record InvariantViolation(Guid CustomerId, Guid? LotId, string Problem);
