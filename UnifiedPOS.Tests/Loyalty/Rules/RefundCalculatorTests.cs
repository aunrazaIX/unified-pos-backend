using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class RefundCalculatorTests
{
    [Fact]
    public void BR_V03_suggestions_are_proportional_to_the_refund_and_round_down()
    {
        RefundCalculator.Suggest(pointsEarned: 33, pointsRedeemed: 0, refundCents: 1000, payableBeforePointsCents: 3300)
            .Should().Be(new RefundSuggestion(10, 0));
        RefundCalculator.Suggest(pointsEarned: 7, pointsRedeemed: 300, refundCents: 1, payableBeforePointsCents: 1000)
            .Should().Be(new RefundSuggestion(0, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(2001)]
    public void BR_V03_refund_must_be_within_the_sale(long refundCents)
    {
        var act = () => RefundCalculator.Suggest(15, 500, refundCents, 2000);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public void BR_V04_restored_points_keep_the_original_expiry_when_it_is_later()
    {
        var original = Local(2027, 4, 30, 23, 59, 59);

        RefundCalculator.RestoreExpiresAt(original, Local(2027, 2, 1), 30, Chicago).Should().Be(original);
    }

    [Fact]
    public void BR_V04_restored_points_get_at_least_the_minimum_life()
    {
        var original = Local(2027, 2, 5, 23, 59, 59);

        RefundCalculator.RestoreExpiresAt(original, Local(2027, 2, 1, 15, 0), 30, Chicago)
            .Should().Be(Local(2027, 3, 3, 23, 59, 59));
    }
}
