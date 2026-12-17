using System.Security.Cryptography;

namespace UnifiedPOS.Application.LoyaltyProgram.Providers;

/// <summary>
/// Stands in where no SMS provider is configured (Production until one is chosen). The API still starts, so POS
/// features are unaffected, but sending a code fails loudly instead of pretending to deliver it.
/// </summary>
public sealed class UnconfiguredOtpProvider : IOtpProvider
{
    public bool IsMock => false;

    public string CreateCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public Task SendAsync(string phoneE164, string code, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No OTP provider is configured (Loyalty:Otp:Provider).");
}
