using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Domain.Loyalty.Rules;

public sealed record RefundSuggestion(int ReversePoints, int RestorePoints);

/// <summary>Point changes for refunds and voids (BR-V03, BR-V04).</summary>
public static class RefundCalculator
{
    /// <summary>
    /// BR-V03: reverse <c>floor(earned × refund / payable)</c> and restore <c>floor(redeemed × refund / payable)</c>,
    /// where payable is the sale's amount before points.
    /// </summary>
    public static RefundSuggestion Suggest(int pointsEarned, int pointsRedeemed, long refundCents, long payableBeforePointsCents)
    {
        if (refundCents <= 0 || refundCents > payableBeforePointsCents)
        {
            throw new DomainError(
                ErrorCodes.ValidationError,
                "Refund amount must be more than 0 and at most the amount payable on the sale.");
        }

        return new RefundSuggestion(
            (int)(pointsEarned * refundCents / payableBeforePointsCents),
            (int)(pointsRedeemed * refundCents / payableBeforePointsCents));
    }

    /// <summary>
    /// BR-V04: restored points that can't go back to their original lots get a new lot expiring at the later of the
    /// earliest original expiry and the end of the local day <paramref name="restoreMinDays"/> from now.
    /// </summary>
    public static DateTimeOffset RestoreExpiresAt(
        DateTimeOffset earliestOriginalExpiry, DateTimeOffset now, int restoreMinDays, TimeZoneInfo timeZone)
    {
        var minimum = ExpiryCalculator.EndOfLocalDay(ExpiryCalculator.LocalDate(now, timeZone).AddDays(restoreMinDays), timeZone);
        return earliestOriginalExpiry > minimum ? earliestOriginalExpiry : minimum;
    }
}
