using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty;

/// <summary>
/// The worked examples EX-01 to EX-14 in docs/02-business-rules.md, on the pure rules. Defaults apply: earn rate 1,
/// no tax. Loyalty.Application.Tests runs the same examples end to end through the services and database.
/// </summary>
public class WorkedExampleTests
{
    [Fact]
    public void EX_01_promo_discount_earns_on_the_net_amount()
    {
        var sale = EarnCalculator.Calculate(grossCents: 2000, discountCents: 200, taxCents: 0, pointsValueCents: 0, voided: false, Defaults);

        sale.EligibleCents.Should().Be(1800);
        sale.PointsEarned.Should().Be(18);
        ExpiryCalculator.ExpiresAt(Local(2026, 11, 10), Defaults.ExpiryDays, Chicago)
            .Should().Be(Local(2027, 2, 8, 23, 59, 59), "the new lot expires per BR-P01");
    }

    [Fact]
    public void EX_02_redeem_500_on_20_dollars_pays_15_and_earns_15_across_lots()
    {
        var lots = new[]
        {
            new LotBalance(Id(1), 300, Local(2027, 1, 10), Local(2026, 10, 12)),
            new LotBalance(Id(2), 400, Local(2027, 2, 1), Local(2026, 11, 3)),
        };

        var redemption = RedemptionCalculator.Calculate(500, availablePoints: 700, payableBeforePointsCents: 2000, Defaults);
        var sale = EarnCalculator.Calculate(2000, 0, 0, redemption.ValueCents, voided: false, Defaults);
        var allocation = LotAllocator.Allocate(lots, redemption.PointsApplied);

        redemption.PointsApplied.Should().Be(500);
        redemption.ValueCents.Should().Be(500);
        sale.NetPaidCents.Should().Be(1500);
        sale.PointsEarned.Should().Be(15);
        allocation.Takes.Should().Equal(new LotTake(Id(1), 300), new LotTake(Id(2), 200));
    }

    [Fact]
    public void EX_03_redemption_is_capped_at_the_amount_payable_and_the_remainder_earns_nothing()
    {
        var redemption = RedemptionCalculator.Calculate(1000, availablePoints: 5000, payableBeforePointsCents: 750, Defaults);
        var sale = EarnCalculator.Calculate(750, 0, 0, redemption.ValueCents, voided: false, Defaults);

        redemption.PointsApplied.Should().Be(700);
        redemption.ValueCents.Should().Be(700);
        redemption.Capped.Should().BeTrue();
        sale.NetPaidCents.Should().Be(50);
        sale.PointsEarned.Should().Be(0, "so no lot is created (BR-E06)");
    }

    [Fact]
    public void EX_04_points_round_down()
    {
        EarnCalculator.Calculate(999, 0, 0, 0, voided: false, Defaults).PointsEarned.Should().Be(9);
    }

    [Fact]
    public void EX_05_redemption_takes_the_soonest_expiring_lots_first()
    {
        var lots = new[]
        {
            new LotBalance(Id(3), 200, Local(2027, 3, 1), Local(2026, 12, 1)),
            new LotBalance(Id(1), 50, Local(2027, 1, 10), Local(2026, 10, 12)),
            new LotBalance(Id(2), 100, Local(2027, 2, 1), Local(2026, 11, 3)),
        };

        var allocation = LotAllocator.Allocate(lots, 100);

        allocation.Takes.Should().Equal(new LotTake(Id(1), 50), new LotTake(Id(2), 50));
        allocation.Shortfall.Should().Be(0);
    }

    [Fact]
    public void EX_06_balance_below_the_request_is_rejected()
    {
        var act = () => RedemptionCalculator.Calculate(100, availablePoints: 90, payableBeforePointsCents: 2000, Defaults);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.InsufficientPoints);
    }

    [Fact]
    public void EX_07_amount_off_the_100_point_steps_is_rejected()
    {
        var act = () => RedemptionCalculator.Calculate(150, availablePoints: 1000, payableBeforePointsCents: 2000, Defaults);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.InvalidRedemptionAmount);
    }

    [Fact]
    public void EX_08_voided_sale_earns_nothing()
    {
        EarnCalculator.Calculate(3000, 0, 0, 0, voided: true, Defaults).PointsEarned.Should().Be(0);
    }

    [Fact]
    public void EX_09_lot_earned_Nov_1_expires_Jan_30_and_feeds_the_January_raffle()
    {
        var earnedAt = Local(2026, 11, 1);

        var expiresAt = ExpiryCalculator.ExpiresAt(earnedAt, Defaults.ExpiryDays, Chicago);

        expiresAt.Should().Be(Local(2027, 1, 30, 23, 59, 59));
        ExpiryCalculator.ReminderDate(expiresAt, Defaults.ExpiryReminderDaysBefore, Chicago).Should().Be(new DateOnly(2027, 1, 23));
        ExpiryCalculator.IsExpired(expiresAt, Local(2027, 1, 30, 23, 0)).Should().BeFalse();
        ExpiryCalculator.IsExpired(expiresAt, Local(2027, 1, 31, 2, 0)).Should().BeTrue("the job runs on Jan 31");
        var used = LotAllocator.Allocate([new LotBalance(Id(1), 120, expiresAt, earnedAt)], 20);
        (120 - used.Allocated).Should().Be(100, "the job expires the 100 points left");
        RaffleCalculator.PeriodContaining(ExpiryCalculator.LocalDate(expiresAt, Chicago), RaffleFrequency.Monthly)
            .Should().Be(new RafflePeriod(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)),
                "the local expiry date is in January even though it is Jan 31 in UTC");
    }

    [Fact]
    public void EX_10_entries_are_whole_hundreds_of_expired_points()
    {
        RaffleCalculator.Entries(250, Defaults.RafflePointsPerEntry).Should().Be(2);
        RaffleCalculator.Entries(90, Defaults.RafflePointsPerEntry).Should().Be(0);
        RaffleCalculator.Entries(100, Defaults.RafflePointsPerEntry).Should().Be(1);
    }

    [Fact]
    public void EX_11_full_refund_of_the_EX_02_sale_reverses_15_and_restores_500()
    {
        RefundCalculator.Suggest(pointsEarned: 15, pointsRedeemed: 500, refundCents: 2000, payableBeforePointsCents: 2000)
            .Should().Be(new RefundSuggestion(15, 500));
    }

    [Fact]
    public void EX_12_partial_refund_of_6_dollars_reverses_4_and_restores_150()
    {
        RefundCalculator.Suggest(pointsEarned: 15, pointsRedeemed: 500, refundCents: 600, payableBeforePointsCents: 2000)
            .Should().Be(new RefundSuggestion(4, 150));
    }

    [Fact]
    public void EX_13_reversal_larger_than_the_balance_takes_what_is_left_and_records_the_shortfall()
    {
        var lots = new[] { new LotBalance(Id(1), 10, Local(2027, 1, 10), Local(2026, 10, 12)) };

        var allocation = LotAllocator.Allocate(lots, 15);

        allocation.Allocated.Should().Be(10);
        allocation.Shortfall.Should().Be(5);
    }

    [Fact]
    public void EX_14_a_5000_cent_prize_paid_as_points_is_5000_points()
    {
        RaffleCalculator.PrizePoints(Defaults.RafflePrizeCents, Defaults.RedeemPointsPerDollar).Should().Be(5000);
    }
}
