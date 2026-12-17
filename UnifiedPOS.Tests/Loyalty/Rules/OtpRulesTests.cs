using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class OtpRulesTests
{
    private static readonly DateTimeOffset _created = new(2026, 11, 1, 15, 0, 0, TimeSpan.Zero);

    private static OtpChallenge Challenge(int attempts = 0, DateTimeOffset? consumedAt = null) => new()
    {
        PhoneE164 = "+13465550123",
        CodeHash = "x",
        CreatedAt = _created,
        ExpiresAt = OtpRules.ExpiresAt(_created),
        Attempts = attempts,
        ConsumedAt = consumedAt,
    };

    [Theory]
    [InlineData("123456", true)]
    [InlineData("000000", true)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("12345a", false)]
    [InlineData("１２３４５６", false)]
    [InlineData(null, false)]
    public void BR_R03_code_is_6_digits(string? code, bool valid) =>
        OtpRules.IsWellFormed(code).Should().Be(valid);

    [Fact]
    public void BR_R03_code_is_valid_for_10_minutes()
    {
        var challenge = Challenge();

        challenge.ExpiresAt.Should().Be(_created.AddMinutes(10));
        OtpRules.EnsureUsable(challenge, _created.AddMinutes(10).AddSeconds(-1));
        var expired = () => OtpRules.EnsureUsable(challenge, _created.AddMinutes(10));
        expired.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.OtpExpired);
    }

    [Fact]
    public void BR_R03_five_attempts()
    {
        OtpRules.EnsureUsable(Challenge(attempts: 4), _created);

        var act = () => OtpRules.EnsureUsable(Challenge(attempts: 5), _created);

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.OtpTooManyAttempts);
    }

    [Fact]
    public void BR_R03_too_many_attempts_wins_over_expiry()
    {
        var act = () => OtpRules.EnsureUsable(Challenge(attempts: 5), _created.AddHours(1));

        act.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.OtpTooManyAttempts);
    }

    [Fact]
    public void BR_R03_a_missing_or_used_challenge_is_an_invalid_code()
    {
        var missing = () => OtpRules.EnsureUsable(null, _created);
        var used = () => OtpRules.EnsureUsable(Challenge(consumedAt: _created), _created);

        missing.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.OtpInvalid);
        used.Should().Throw<DomainError>().Which.Code.Should().Be(ErrorCodes.OtpInvalid);
    }

    [Fact]
    public void BR_R03_resend_after_60_seconds()
    {
        OtpRules.EnsureCanResend(null, _created);
        OtpRules.EnsureCanResend(_created, _created.AddSeconds(60));

        var act = () => OtpRules.EnsureCanResend(_created, _created.AddSeconds(45));

        act.Should().Throw<DomainError>().Where(e => e.Code == ErrorCodes.OtpResendTooSoon && e.Message.Contains("15 seconds"));
    }
}
