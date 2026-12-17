using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class EarnCalculatorTests
{
    [Fact]
    public void BR_E01_points_are_earned_on_any_purchase()
    {
        EarnCalculator.Calculate(100, 0, 0, 0, voided: false, Defaults).PointsEarned.Should().Be(1);
    }

    [Fact]
    public void BR_E02_points_on_net_after_discounts()
    {
        var sale = EarnCalculator.Calculate(5000, 1500, 0, 0, voided: false, Defaults);

        sale.PayableBeforePointsCents.Should().Be(3500);
        sale.PointsEarned.Should().Be(35);
    }

    [Fact]
    public void BR_E03_the_part_paid_with_points_earns_nothing()
    {
        var sale = EarnCalculator.Calculate(5000, 0, 0, pointsValueCents: 3000, voided: false, Defaults);

        sale.NetPaidCents.Should().Be(2000);
        sale.PointsEarned.Should().Be(20);
    }

    [Theory]
    [InlineData(1999, 1, 19)]
    [InlineData(1999, 2, 39)]
    [InlineData(50, 1, 0)]
    [InlineData(0, 1, 0)]
    public void BR_E04_points_are_floor_of_eligible_times_rate_over_100(long eligibleCents, int rate, int expected)
    {
        EarnCalculator.PointsFor(eligibleCents, rate).Should().Be(expected);
    }

    [Fact]
    public void BR_E04_tax_counts_only_when_the_setting_says_so()
    {
        EarnCalculator.Calculate(1000, 0, 500, 0, voided: false, Defaults).PointsEarned.Should().Be(10);
        EarnCalculator.Calculate(1000, 0, 500, 0, voided: false, Defaults with { EarnIncludeTax = true })
            .PointsEarned.Should().Be(15);
    }

    [Fact]
    public void BR_E04_the_rate_comes_from_settings()
    {
        EarnCalculator.Calculate(1000, 0, 0, 0, voided: false, Defaults with { EarnPointsPerDollar = 2 })
            .PointsEarned.Should().Be(20);
    }

    [Fact]
    public void BR_E05_voided_sales_earn_nothing()
    {
        var sale = EarnCalculator.Calculate(3000, 0, 0, 0, voided: true, Defaults);

        sale.PointsEarned.Should().Be(0);
        sale.NetPaidCents.Should().Be(3000);
    }

    [Theory]
    [InlineData(-1, 0, 0, 0)]
    [InlineData(1000, -1, 0, 0)]
    [InlineData(1000, 1001, 0, 0)]
    [InlineData(1000, 0, -1, 0)]
    [InlineData(1000, 0, 0, 1001)]
    [InlineData(1000, 500, 0, 501)]
    [InlineData(1000, 0, 0, -1)]
    public void Impossible_amounts_are_rejected(long gross, long discount, long tax, long pointsValue)
    {
        var act = () => EarnCalculator.Calculate(gross, discount, tax, pointsValue, voided: false, Defaults);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public void Fuel_line_totals_round_down_to_the_cent()
    {
        EarnCalculator.LineTotalCents(10.437m, 329).Should().Be(3433);
        EarnCalculator.LineTotalCents(2, 249).Should().Be(498);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(-1, 100)]
    [InlineData(1, -1)]
    public void Line_needs_a_positive_quantity_and_a_price(decimal qty, long price)
    {
        var act = () => EarnCalculator.LineTotalCents(qty, price);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.ValidationError);
    }
}
