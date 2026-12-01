using UnifiedPOS.Domain.Enums;

namespace UnifiedPOS.Application.Common;

public static class AlphaTaxCalculator
{
    public const long MaximumAmountCents = 10_000_000_000L;
    public const int MaximumRateBasisPoints = 10_000;
    private const int BasisPointDenominator = 10_000;

    public static void ValidateSettings(int rateBasisPoints, TaxMode mode)
    {
        if (rateBasisPoints is < 0 or > MaximumRateBasisPoints || !Enum.IsDefined(mode))
            throw PosException.Invalid("Tax rate must be an integer from 0 to 10000 basis points and mode must be Exclusive (0) or Inclusive (1).");
    }

    public static TaxAmounts Calculate(long enteredAmountCents, bool enabled, int rateBasisPoints, TaxMode mode)
    {
        ValidateSettings(rateBasisPoints, mode);
        if (enteredAmountCents is < 0 or > MaximumAmountCents) throw PosException.Invalid("Entered amount exceeds the minor-unit limit.");
        var appliedRate = enabled ? rateBasisPoints : 0;
        // Round once per cart, to nearest minor unit; exact halves round up. All amounts are nonnegative.
        var denominator = mode == TaxMode.Inclusive ? checked(BasisPointDenominator + appliedRate) : BasisPointDenominator;
        var tax = checked((checked(enteredAmountCents * appliedRate) + denominator / 2) / denominator);
        var subtotal = mode == TaxMode.Inclusive ? checked(enteredAmountCents - tax) : enteredAmountCents;
        var total = checked(subtotal + tax);
        if (total > MaximumAmountCents) throw PosException.Invalid("Tax-inclusive total exceeds 10,000,000,000 minor units.");
        return new(subtotal, tax, total, enabled, appliedRate, mode);
    }
}

public record TaxAmounts(long SubtotalCents, long TaxAmountCents, long TotalCents, bool TaxEnabled, int TaxRateBasisPoints, TaxMode TaxMode);
