using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <summary>
/// BR-R03: one-time codes that verify a phone. 6 digits, valid 10 minutes, 5 attempts, a new code after 60 seconds.
/// Security limits rather than program settings, so they are constants (docs/08).
/// </summary>
public static class OtpRules
{
    public const int CodeLength = 6;
    public const int MaxAttempts = 5;
    public static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendAfter = TimeSpan.FromSeconds(60);

    public static DateTimeOffset ExpiresAt(DateTimeOffset createdAt) => createdAt + ValidFor;

    /// <summary>When a new code may be sent after one created at <paramref name="lastCreatedAt"/>.</summary>
    public static DateTimeOffset ResendAt(DateTimeOffset lastCreatedAt) => lastCreatedAt + ResendAfter;

    /// <summary>Throws <c>OTP_RESEND_TOO_SOON</c> while the previous code is less than 60 seconds old.</summary>
    public static void EnsureCanResend(DateTimeOffset? lastCreatedAt, DateTimeOffset now)
    {
        if (lastCreatedAt is { } last && now < ResendAt(last))
        {
            var wait = (int)Math.Ceiling((ResendAt(last) - now).TotalSeconds);
            throw new DomainError(ErrorCodes.OtpResendTooSoon, $"Wait {wait} seconds before asking for a new code.");
        }
    }

    public static bool IsWellFormed(string? code) =>
        code is { Length: CodeLength } && code.All(char.IsAsciiDigit);

    /// <summary>
    /// Checks a challenge before its code is compared: throws <c>OTP_TOO_MANY_ATTEMPTS</c> once 5 wrong codes were
    /// tried and <c>OTP_EXPIRED</c> after 10 minutes. A used challenge is treated as missing.
    /// </summary>
    public static void EnsureUsable(OtpChallenge? challenge, DateTimeOffset now)
    {
        if (challenge is null || challenge.ConsumedAt is not null)
        {
            throw new DomainError(ErrorCodes.OtpInvalid, "That code is not right. Ask for a new one.");
        }
        if (challenge.Attempts >= MaxAttempts)
        {
            throw new DomainError(ErrorCodes.OtpTooManyAttempts, "Too many wrong codes. Ask for a new one.");
        }
        if (now >= challenge.ExpiresAt)
        {
            throw new DomainError(ErrorCodes.OtpExpired, "That code has expired. Ask for a new one.");
        }
    }
}
