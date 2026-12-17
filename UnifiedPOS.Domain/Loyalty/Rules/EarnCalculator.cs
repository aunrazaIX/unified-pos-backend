using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <summary>The amounts of one sale, as defined in docs/02-business-rules.md (Earning). All integer cents.</summary>
public sealed record SaleAmounts(
    long GrossCents,
    long DiscountCents,
    long TaxCents,
    long PayableBeforePointsCents,
    long PointsValueCents,
    long NetPaidCents,
    long EligibleCents,
    int PointsEarned);

/// <summary>Eligible spend and points earned (BR-E01 to BR-E05).</summary>
public static class EarnCalculator
{
    /// <summary>Line total for a quantity (fuel in gallons may be fractional), rounded down to a cent.</summary>
    public static long LineTotalCents(decimal qty, long unitPriceCents)
    {
        if (qty <= 0 || unitPriceCents < 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Quantity must be positive and price must not be negative.");
        }
        return (long)decimal.Floor(qty * unitPriceCents);
    }

    public static SaleAmounts Calculate(
        long grossCents,
        long discountCents,
        long taxCents,
        long pointsValueCents,
        bool voided,
        ProgramSettingsSnapshot settings)
    {
        if (grossCents < 0 || taxCents < 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Amounts must not be negative.");
        }
        if (discountCents < 0 || discountCents > grossCents)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Discount must be between 0 and the gross amount.");
        }

        // BR-E02: net of discounts. BR-E03: the part paid with points earns nothing.
        var payable = grossCents - discountCents;
        if (pointsValueCents < 0 || pointsValueCents > payable)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Points value must be between 0 and the amount payable.");
        }
        var netPaid = payable - pointsValueCents;
        var eligible = netPaid + (settings.EarnIncludeTax ? taxCents : 0);

        // BR-E05: voided sales earn nothing.
        var points = voided ? 0 : PointsFor(eligible, settings.EarnPointsPerDollar);

        return new SaleAmounts(grossCents, discountCents, taxCents, payable, pointsValueCents, netPaid, eligible, points);
    }

    /// <summary>BR-E04: <c>floor(eligible_cents × points_per_dollar / 100)</c>.</summary>
    public static int PointsFor(long eligibleCents, int pointsPerDollar) =>
        eligibleCents <= 0 ? 0 : checked((int)(eligibleCents * pointsPerDollar / 100));
}
