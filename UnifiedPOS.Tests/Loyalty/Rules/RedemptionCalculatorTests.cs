using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class RedemptionCalculatorTests
{
    [Fact]
    public void BR_X01_100_points_are_worth_1_dollar()
    {
        RedemptionCalculator.ValueCents(100, Defaults).Should().Be(100);
        RedemptionCalculator.ValueCents(1200, Defaults).Should().Be(1200);
        RedemptionCalculator.ValueCents(100, Defaults with { RedeemPointsPerDollar = 200 }).Should().Be(50);
    }

    [Fact]
    public void BR_X02_points_apply_to_the_whole_transaction()
    {
        // Payable after discounts is the only limit; no product restrictions.
        var result = RedemptionCalculator.Calculate(2000, 5000, payableBeforePointsCents: 2000, Defaults);

        result.PointsApplied.Should().Be(2000);
        result.Capped.Should().BeFalse();
    }

    [Theory]
    [InlineData(50)]
    [InlineData(99)]
    [InlineData(150)]
    [InlineData(1001)]
    public void BR_X03_minimum_and_steps(int requested)
    {
        var act = () => RedemptionCalculator.Calculate(requested, 5000, 10_000, Defaults);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.InvalidRedemptionAmount);
    }

    [Fact]
    public void BR_X03_minimum_and_steps_come_from_settings()
    {
        var settings = Defaults with { RedeemMinPoints = 500, RedeemIncrementPoints = 250 };

        RedemptionCalculator.Calculate(750, 5000, 10_000, settings).PointsApplied.Should().Be(750);
        var belowMinimum = () => RedemptionCalculator.Calculate(250, 5000, 10_000, settings);
        belowMinimum.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.InvalidRedemptionAmount);
    }

    [Fact]
    public void BR_X03_insufficient_points_is_checked_against_what_is_actually_redeemed()
    {
        // Capped to 700 by the amount payable; 750 available is enough.
        RedemptionCalculator.Calculate(1000, availablePoints: 750, payableBeforePointsCents: 750, Defaults)
            .PointsApplied.Should().Be(700);

        var act = () => RedemptionCalculator.Calculate(1000, availablePoints: 600, payableBeforePointsCents: 750, Defaults);
        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.InsufficientPoints);
    }

    [Fact]
    public void BR_X04_cap_at_the_largest_step_that_fits()
    {
        var result = RedemptionCalculator.Calculate(1000, 5000, payableBeforePointsCents: 999, Defaults);

        result.Should().Be(new RedemptionResult(1000, 900, 900, Capped: true));
    }

    [Fact]
    public void BR_X04_nothing_is_redeemed_when_no_step_fits()
    {
        var result = RedemptionCalculator.Calculate(100, 50, payableBeforePointsCents: 99, Defaults);

        result.PointsApplied.Should().Be(0);
        result.ValueCents.Should().Be(0);
        result.Capped.Should().BeTrue();
    }

    [Fact]
    public void BR_X06_partial_payment_with_points_is_allowed()
    {
        var result = RedemptionCalculator.Calculate(300, 5000, payableBeforePointsCents: 1000, Defaults);
        var sale = EarnCalculator.Calculate(1000, 0, 0, result.ValueCents, voided: false, Defaults);

        sale.NetPaidCents.Should().Be(700);
    }

    [Fact]
    public void No_redemption_requested_is_valid_even_with_no_points()
    {
        RedemptionCalculator.Calculate(0, 0, 1000, Defaults).Should().Be(RedemptionResult.None);
    }

    [Fact]
    public void Negative_request_is_a_validation_error()
    {
        var act = () => RedemptionCalculator.Calculate(-100, 1000, 1000, Defaults);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.ValidationError);
    }
}
