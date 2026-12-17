using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class ExpiryCalculatorTests
{
    [Fact]
    public void BR_P01_expires_at_end_of_the_local_day_90_days_after_earning()
    {
        // 23:30 local on Mar 2 is already Mar 3 in UTC; the local date counts.
        var expiresAt = ExpiryCalculator.ExpiresAt(Local(2027, 3, 2, 23, 30), 90, Chicago);

        expiresAt.Should().Be(Local(2027, 5, 31, 23, 59, 59));
        expiresAt.Offset.Should().Be(TimeSpan.Zero, "timestamps are stored in UTC");
    }

    [Fact]
    public void BR_P01_end_of_day_follows_daylight_saving_time()
    {
        // CDT (UTC-5) in July, CST (UTC-6) in January.
        ExpiryCalculator.EndOfLocalDay(new DateOnly(2027, 7, 4), Chicago)
            .Should().Be(new DateTimeOffset(2027, 7, 5, 4, 59, 59, TimeSpan.Zero));
        ExpiryCalculator.EndOfLocalDay(new DateOnly(2027, 1, 4), Chicago)
            .Should().Be(new DateTimeOffset(2027, 1, 5, 5, 59, 59, TimeSpan.Zero));
    }

    [Fact]
    public void BR_P01_expiry_days_come_from_settings()
    {
        ExpiryCalculator.ExpiresAt(Local(2027, 1, 1), 30, Chicago).Should().Be(Local(2027, 1, 31, 23, 59, 59));
    }

    [Fact]
    public void BR_P02_a_lot_is_due_once_its_expiry_has_passed()
    {
        var expiresAt = Local(2027, 1, 30, 23, 59, 59);

        ExpiryCalculator.IsExpired(expiresAt, expiresAt).Should().BeFalse();
        ExpiryCalculator.IsExpired(expiresAt, expiresAt.AddSeconds(1)).Should().BeTrue();
    }

    [Fact]
    public void BR_P03_reminder_cutoff_is_the_end_of_the_day_N_days_ahead()
    {
        var cutoff = ExpiryCalculator.ReminderCutoff(Local(2027, 1, 23, 10, 0), 7, Chicago);

        cutoff.Should().Be(Local(2027, 1, 30, 23, 59, 59));
        ExpiryCalculator.ReminderCutoff(Local(2027, 1, 22, 10, 0), 7, Chicago).Should().BeBefore(Local(2027, 1, 30, 23, 59, 59));
    }

    [Fact]
    public void Start_of_a_skipped_local_hour_moves_to_the_first_valid_time()
    {
        // Sao Paulo skipped midnight on 2018-11-04 (clocks went from 00:00 to 01:00).
        var saoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

        var start = ExpiryCalculator.StartOfLocalDay(new DateOnly(2018, 11, 4), saoPaulo);

        start.Should().Be(new DateTimeOffset(2018, 11, 4, 3, 0, 0, TimeSpan.Zero));
    }
}
