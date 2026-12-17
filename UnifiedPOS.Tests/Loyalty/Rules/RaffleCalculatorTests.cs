using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class RaffleCalculatorTests
{
    private static readonly byte[] _seed = Enumerable.Range(0, RaffleCalculator.SeedLength).Select(i => (byte)i).ToArray();

    [Theory]
    [InlineData("2027-02-14", RaffleFrequency.Monthly, "2027-02-01", "2027-02-28")]
    [InlineData("2028-02-29", RaffleFrequency.Monthly, "2028-02-01", "2028-02-29")]
    [InlineData("2027-12-31", RaffleFrequency.Monthly, "2027-12-01", "2027-12-31")]
    [InlineData("2027-02-14", RaffleFrequency.Quarterly, "2027-01-01", "2027-03-31")]
    [InlineData("2027-11-30", RaffleFrequency.Quarterly, "2027-10-01", "2027-12-31")]
    public void BR_F02_periods_are_calendar_months_or_quarters(string date, RaffleFrequency frequency, string start, string end)
    {
        RaffleCalculator.PeriodContaining(DateOnly.Parse(date), frequency)
            .Should().Be(new RafflePeriod(DateOnly.Parse(start), DateOnly.Parse(end)));
    }

    [Fact]
    public void BR_F02_after_a_frequency_change_the_new_period_starts_after_the_previous_one()
    {
        // January was monthly; the frequency is now quarterly.
        var period = RaffleCalculator.PeriodContaining(new DateOnly(2027, 2, 10), RaffleFrequency.Quarterly,
            previousEnd: new DateOnly(2027, 1, 31));

        period.Should().Be(new RafflePeriod(new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 31)));
    }

    [Fact]
    public void BR_F02_a_new_period_ends_before_the_next_existing_one()
    {
        var period = RaffleCalculator.PeriodContaining(new DateOnly(2027, 1, 10), RaffleFrequency.Quarterly,
            nextStart: new DateOnly(2027, 2, 1));

        period.Should().Be(new RafflePeriod(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)));
        period.Contains(new DateOnly(2027, 1, 31)).Should().BeTrue();
        period.Contains(new DateOnly(2027, 2, 1)).Should().BeFalse();
    }

    [Fact]
    public void BR_F03_leftover_points_make_no_entry()
    {
        RaffleCalculator.Entries(199, 100).Should().Be(1);
        RaffleCalculator.Entries(0, 100).Should().Be(0);
        RaffleCalculator.Entries(500, 250).Should().Be(2);
    }

    [Fact]
    public void BR_F04_winners_are_distinct_and_only_customers_with_entries_can_win()
    {
        var candidates = new[]
        {
            new RaffleCandidate(Id(1), 3),
            new RaffleCandidate(Id(2), 0),
            new RaffleCandidate(Id(3), 1),
        };

        var winners = RaffleCalculator.Draw(candidates, 5, _seed);

        winners.Select(w => w.CustomerId).Should().BeEquivalentTo([Id(1), Id(3)]);
    }

    [Fact]
    public void BR_F04_selection_is_weighted_by_entries()
    {
        var candidates = new[] { new RaffleCandidate(Id(1), 9), new RaffleCandidate(Id(2), 1) };

        var heavyWins = Enumerable.Range(0, 2000)
            .Select(_ => RaffleCalculator.Draw(candidates, 1, RaffleCalculator.NewSeed())[0].CustomerId)
            .Count(id => id == Id(1));

        heavyWins.Should().BeInRange(1700, 1900, "9 of 10 entries should win about 90% of draws");
    }

    [Fact]
    public void BR_F04_each_customer_appears_once()
    {
        var act = () => RaffleCalculator.Draw([new RaffleCandidate(Id(1), 1), new RaffleCandidate(Id(1), 2)], 1, _seed);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void BR_F05_the_same_seed_reproduces_the_draw_whatever_the_input_order()
    {
        var candidates = Enumerable.Range(1, 50).Select(i => new RaffleCandidate(Id(i), i % 7)).ToList();

        var first = RaffleCalculator.Draw(candidates, 3, _seed);
        var again = RaffleCalculator.Draw(Enumerable.Reverse(candidates), 3, _seed);

        again.Should().Equal(first);
        first.Should().HaveCount(3);
    }

    [Fact]
    public void BR_F05_seeds_are_32_random_bytes()
    {
        var seed = RaffleCalculator.NewSeed();

        seed.Should().HaveCount(RaffleCalculator.SeedLength);
        RaffleCalculator.NewSeed().Should().NotEqual(seed);
        var wrongLength = () => RaffleCalculator.Draw([], 1, new byte[16]);
        wrongLength.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(5000, 100, 5000)]
    [InlineData(10000, 100, 10000)]
    [InlineData(7500, 200, 15000)]
    public void BR_F06_points_prize_is_prize_cents_times_points_per_dollar_over_100(long prizeCents, int pointsPerDollar, int expected)
    {
        RaffleCalculator.PrizePoints(prizeCents, pointsPerDollar).Should().Be(expected);
    }
}
