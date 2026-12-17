using UnifiedPOS.Application.LoyaltyProgram.Providers;

namespace UnifiedPOS.API.Loyalty;

/// <summary>Registers the loyalty providers from <c>Loyalty:Otp:Provider</c> (Mock or None).</summary>
public static class LoyaltyProviders
{
    public const string Mock = "Mock";
    public const string None = "None";

    public static IServiceCollection AddLoyaltyProviders(this IServiceCollection services, IConfiguration configuration, bool isProduction)
    {
        var otp = configuration["Loyalty:Otp:Provider"] ?? (isProduction ? None : Mock);
        if (string.Equals(otp, Mock, StringComparison.OrdinalIgnoreCase))
        {
            // The mock sends nothing and always uses the same code, so it can never run where real customers sign in.
            if (isProduction)
            {
                throw new InvalidOperationException("Loyalty:Otp:Provider 'Mock' is not allowed in Production.");
            }
            services.AddSingleton<IOtpProvider, MockOtpProvider>();
        }
        else if (string.Equals(otp, None, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IOtpProvider, UnconfiguredOtpProvider>();
        }
        else
        {
            throw new InvalidOperationException($"Loyalty:Otp:Provider '{otp}' is not supported (use {Mock} or {None}).");
        }
        return services.AddSingleton<IPushProvider, InAppOnlyPushProvider>();
    }
}
