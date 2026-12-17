namespace UnifiedPOS.Application.LoyaltyProgram.Providers;

/// <summary>Sends one-time codes to verify a phone (BR-R03). Vendor SDK calls stay inside the implementation.</summary>
public interface IOtpProvider
{
    /// <summary>True for the mock provider, whose fixed code is never to be used outside development.</summary>
    bool IsMock { get; }

    /// <summary>A new code to send.</summary>
    string CreateCode();

    Task SendAsync(string phoneE164, string code, CancellationToken cancellationToken);
}

/// <summary>Development provider: the code is always <c>123456</c> and nothing is sent.</summary>
public sealed class MockOtpProvider : IOtpProvider
{
    public const string Code = "123456";

    public bool IsMock => true;

    public string CreateCode() => Code;

    public Task SendAsync(string phoneE164, string code, CancellationToken cancellationToken) => Task.CompletedTask;
}
