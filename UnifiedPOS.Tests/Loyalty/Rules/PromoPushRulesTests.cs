using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Rules;
using UnifiedPOS.Domain.Loyalty.Settings;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class PromoPushRulesTests
{
    // 14:00 in Chicago: outside the default 21:00-08:00 quiet hours.
    private static readonly DateTimeOffset _afternoon = Local(2026, 11, 2, 14);
    private static readonly PromoCandidate _promo = new(Id(1), Priority: 0, StartsAt: Local(2026, 11, 1));

    private static PromoPushDecision Decide(
        bool optIn = true,
        PromoCandidate[]? promos = null,
        DateTimeOffset? lastPush = null,
        DateTimeOffset? now = null,
        ProgramSettingsSnapshot? settings = null) =>
        PromoPushRules.Decide(optIn, promos ?? [_promo], lastPush, now ?? _afternoon, settings ?? Defaults);

    [Fact]
    public void BR_M02_pushes_when_every_condition_holds()
    {
        var decision = Decide();

        decision.Should().Be(new PromoPushDecision(PromoPushOutcome.Sent, Id(1)));
        decision.Push.Should().BeTrue();
    }

    [Fact]
    public void BR_M02_no_push_without_an_active_promotion() =>
        Decide(promos: []).Should().Be(new PromoPushDecision(PromoPushOutcome.NoActivePromotion, null));

    [Fact]
    public void BR_M02_no_push_without_push_opt_in_but_the_offer_is_still_shown() =>
        Decide(optIn: false).Should().Be(new PromoPushDecision(PromoPushOutcome.PushOptOut, Id(1)));

    [Fact]
    public void BR_M02_cooldown_since_the_last_promo_push()
    {
        Decide(lastPush: _afternoon.AddHours(-23)).Outcome.Should().Be(PromoPushOutcome.Cooldown);
        Decide(lastPush: _afternoon.AddHours(-24)).Outcome.Should().Be(PromoPushOutcome.Sent);
        Decide(lastPush: _afternoon.AddHours(-3), settings: Defaults with { PromoPushCooldownHours = 2 })
            .Outcome.Should().Be(PromoPushOutcome.Sent);
    }

    [Theory]
    [InlineData(20, 59, PromoPushOutcome.Sent)]
    [InlineData(21, 0, PromoPushOutcome.QuietHours)]
    [InlineData(23, 30, PromoPushOutcome.QuietHours)]
    [InlineData(3, 0, PromoPushOutcome.QuietHours)]
    [InlineData(7, 59, PromoPushOutcome.QuietHours)]
    [InlineData(8, 0, PromoPushOutcome.Sent)]
    public void BR_M02_quiet_hours_are_local_time(int hour, int minute, PromoPushOutcome expected) =>
        Decide(now: Local(2026, 11, 2, hour, minute)).Outcome.Should().Be(expected);

    [Fact]
    public void BR_M02_quiet_hours_come_from_settings()
    {
        var settings = Defaults with { PromoQuietHours = new QuietHours(new TimeOnly(13, 0), new TimeOnly(15, 0)) };

        Decide(settings: settings).Outcome.Should().Be(PromoPushOutcome.QuietHours);
        Decide(now: Local(2026, 11, 2, 22)).Outcome.Should().Be(PromoPushOutcome.QuietHours);
        Decide(now: Local(2026, 11, 2, 22), settings: settings).Outcome.Should().Be(PromoPushOutcome.Sent);
    }

    [Fact]
    public void BR_M03_highest_priority_then_newest()
    {
        var older = new PromoCandidate(Id(1), Priority: 5, StartsAt: Local(2026, 10, 1));
        var newer = new PromoCandidate(Id(2), Priority: 5, StartsAt: Local(2026, 10, 20));
        var lower = new PromoCandidate(Id(3), Priority: 1, StartsAt: Local(2026, 10, 30));

        PromoPushRules.Pick([older, lower, newer]).Should().Be(newer);
        PromoPushRules.Pick([older, lower]).Should().Be(older);
        PromoPushRules.Pick([]).Should().BeNull();
        Decide(promos: [lower, older, newer]).PromotionId.Should().Be(Id(2));
    }
}
