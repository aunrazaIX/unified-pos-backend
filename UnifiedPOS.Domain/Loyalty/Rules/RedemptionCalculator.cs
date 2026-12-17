using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <param name="RequestedPoints">What the customer asked to redeem.</param>
/// <param name="PointsApplied">What is actually redeemed after capping (BR-X04).</param>
/// <param name="ValueCents">Discount value of <paramref name="PointsApplied"/>.</param>
/// <param name="Capped">True when <paramref name="PointsApplied"/> is less than requested.</param>
public sealed record RedemptionResult(int RequestedPoints, int PointsApplied, long ValueCents, bool Capped)
{
    public static RedemptionResult None { get; } = new(0, 0, 0, false);
}

/// <summary>Validates and caps a redemption (BR-X01 to BR-X04, BR-X06).</summary>
public static class RedemptionCalculator
{
    /// <param name="requestedPoints">Points the customer asked to use; 0 means no redemption.</param>
    /// <param name="availablePoints">Points the customer can spend now.</param>
    /// <param name="payableBeforePointsCents">Gross minus discounts: the most points can pay for (BR-X02, X04).</param>
    public static RedemptionResult Calculate(
        int requestedPoints,
        int availablePoints,
        long payableBeforePointsCents,
        ProgramSettingsSnapshot settings)
    {
        if (requestedPoints < 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Points to redeem must not be negative.");
        }
        if (requestedPoints == 0)
        {
            return RedemptionResult.None;
        }

        // BR-X03: minimum and steps.
        if (requestedPoints < settings.RedeemMinPoints || requestedPoints % settings.RedeemIncrementPoints != 0)
        {
            throw new DomainError(
                ErrorCodes.InvalidRedemptionAmount,
                $"Redeem at least {settings.RedeemMinPoints} points, in steps of {settings.RedeemIncrementPoints}.");
        }

        // BR-X04: cap at the largest valid step that the amount payable covers. Below the minimum nothing fits.
        var maxByValue = payableBeforePointsCents * settings.RedeemPointsPerDollar / 100;
        var maxSteps = maxByValue - (maxByValue % settings.RedeemIncrementPoints);
        var applied = (int)Math.Min(requestedPoints, maxSteps);
        if (applied < settings.RedeemMinPoints)
        {
            applied = 0;
        }

        // BR-X03: the balance must cover what is actually redeemed.
        if (applied > availablePoints)
        {
            throw new DomainError(
                ErrorCodes.InsufficientPoints,
                $"Not enough points: {applied} needed, {availablePoints} available.");
        }

        return new RedemptionResult(requestedPoints, applied, ValueCents(applied, settings), applied < requestedPoints);
    }

    /// <summary>BR-X01: points × 100 / <c>redeem.points_per_dollar</c> cents, rounded down.</summary>
    public static long ValueCents(int points, ProgramSettingsSnapshot settings) =>
        (long)points * 100 / settings.RedeemPointsPerDollar;
}
