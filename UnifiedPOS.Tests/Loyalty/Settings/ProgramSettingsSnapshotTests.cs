using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Tests.Loyalty.Settings;

public class ProgramSettingsSnapshotTests
{
    // The defaults table in docs/02-business-rules.md, as stored JSON.
    public static TheoryData<string, string> DocumentedDefaults => new()
    {
        { "program.timezone", "\"America/Chicago\"" },
        { "earn.points_per_dollar", "1" },
        { "earn.include_tax", "false" },
        { "redeem.points_per_dollar", "100" },
        { "redeem.min_points", "100" },
        { "redeem.increment_points", "100" },
        { "expiry.days", "90" },
        { "expiry.reminder_days_before", "7" },
        { "raffle.frequency", "\"monthly\"" },
        { "raffle.points_per_entry", "100" },
        { "raffle.winners_per_draw", "1" },
        { "raffle.prize_cents", "5000" },
        { "raffle.prize_payout", "\"points\"" },
        { "promo.push_cooldown_hours", "24" },
        { "promo.quiet_hours", "{\"start\":\"21:00\",\"end\":\"08:00\"}" },
        { "geofence.default_radius_m", "200" },
        { "refund.restore_min_days", "30" },
    };

    [Theory]
    [MemberData(nameof(DocumentedDefaults))]
    public void Defaults_match_the_business_rules(string key, string json)
    {
        ProgramSettingsSnapshot.Defaults.ToJsonValues()[key].Should().Be(json);
    }

    [Fact]
    public void Every_key_has_a_definition_and_a_default()
    {
        SettingKeys.All.Select(d => d.Key).Should().BeEquivalentTo(ProgramSettingsSnapshot.Defaults.ToJsonValues().Keys);
        SettingKeys.All.Single(d => d.Key == SettingKeys.RedeemPointsPerDollar).Status.Should().Be(SettingStatus.Confirmed);
        SettingKeys.All.Single(d => d.Key == SettingKeys.EarnPointsPerDollar).Status.Should().Be(SettingStatus.Open);
    }

    [Fact]
    public void Defaults_are_valid()
    {
        ProgramSettingsSnapshot.Defaults.Validate().Should().BeEmpty();
        ProgramSettingsSnapshot.Defaults.TimeZone.Id.Should().Be("America/Chicago");
    }

    [Fact]
    public void Stored_values_override_defaults_and_round_trip()
    {
        var stored = new Dictionary<string, string>
        {
            [SettingKeys.EarnPointsPerDollar] = "2",
            [SettingKeys.RaffleFrequency] = "\"quarterly\"",
            [SettingKeys.RafflePrizePayout] = "\"voucher\"",
            [SettingKeys.PromoQuietHours] = "{\"start\":\"22:30\",\"end\":\"07:00\"}",
            [SettingKeys.EarnIncludeTax] = "true",
        };

        var snapshot = ProgramSettingsSnapshot.FromJsonValues(stored);

        snapshot.EarnPointsPerDollar.Should().Be(2);
        snapshot.RaffleFrequency.Should().Be(RaffleFrequency.Quarterly);
        snapshot.RafflePrizePayout.Should().Be(PrizePayout.Voucher);
        snapshot.PromoQuietHours.Should().Be(new QuietHours(new TimeOnly(22, 30), new TimeOnly(7, 0)));
        snapshot.EarnIncludeTax.Should().BeTrue();
        snapshot.ExpiryDays.Should().Be(90);
        ProgramSettingsSnapshot.FromJsonValues(snapshot.ToJsonValues()).Should().Be(snapshot);
    }

    [Theory]
    [InlineData(SettingKeys.EarnPointsPerDollar, "1.5")]
    [InlineData(SettingKeys.EarnPointsPerDollar, "\"2\"")]
    [InlineData(SettingKeys.EarnIncludeTax, "1")]
    [InlineData(SettingKeys.RaffleFrequency, "\"weekly\"")]
    [InlineData(SettingKeys.Timezone, "null")]
    [InlineData(SettingKeys.PromoQuietHours, "{\"start\":\"9pm\",\"end\":\"08:00\"}")]
    [InlineData(SettingKeys.PromoQuietHours, "{\"start\":\"21:00\"}")]
    [InlineData(SettingKeys.ExpiryDays, "not json")]
    [InlineData("earn.unknown", "1")]
    public void Malformed_values_are_SETTING_INVALID(string key, string json)
    {
        var act = () => ProgramSettingsSnapshot.FromJsonValues(new Dictionary<string, string> { [key] = json });

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.SettingInvalid);
    }

    [Fact]
    public void Rates_and_counts_must_be_positive()
    {
        var snapshot = ProgramSettingsSnapshot.Defaults with
        {
            EarnPointsPerDollar = 0,
            ExpiryDays = -1,
            RaffleWinnersPerDraw = 0,
            RefundRestoreMinDays = 0,
        };

        snapshot.Validate().Select(e => e.Key).Should().BeEquivalentTo(
            [SettingKeys.EarnPointsPerDollar, SettingKeys.ExpiryDays, SettingKeys.RaffleWinnersPerDraw, SettingKeys.RefundRestoreMinDays]);
    }

    [Theory]
    [InlineData(4999, false)]
    [InlineData(5000, true)]
    [InlineData(10000, true)]
    [InlineData(10001, false)]
    public void Prize_must_be_between_50_and_100_dollars(long prizeCents, bool valid)
    {
        (ProgramSettingsSnapshot.Defaults with { RafflePrizeCents = prizeCents }).Validate().Should().HaveCount(valid ? 0 : 1);
    }

    [Fact]
    public void Minimum_redemption_must_be_a_multiple_of_the_step()
    {
        var snapshot = ProgramSettingsSnapshot.Defaults with { RedeemMinPoints = 150 };

        snapshot.Validate().Should().ContainSingle().Which.Key.Should().Be(SettingKeys.RedeemMinPoints);
        var act = () => snapshot.EnsureValid();
        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.SettingInvalid);
    }

    [Fact]
    public void Time_zone_must_exist()
    {
        (ProgramSettingsSnapshot.Defaults with { TimeZoneId = "Mars/Olympus_Mons" }).Validate()
            .Should().ContainSingle().Which.Key.Should().Be(SettingKeys.Timezone);
    }

    [Theory]
    [InlineData("21:00", true)]
    [InlineData("23:59", true)]
    [InlineData("03:00", true)]
    [InlineData("08:00", false)]
    [InlineData("12:00", false)]
    public void Quiet_hours_can_cross_midnight(string time, bool quiet)
    {
        ProgramSettingsSnapshot.Defaults.PromoQuietHours.Contains(TimeOnly.Parse(time)).Should().Be(quiet);
    }

    [Fact]
    public void Quiet_hours_within_one_day()
    {
        var window = new QuietHours(new TimeOnly(1, 0), new TimeOnly(5, 0));

        window.Contains(new TimeOnly(2, 0)).Should().BeTrue();
        window.Contains(new TimeOnly(5, 0)).Should().BeFalse();
    }
}
