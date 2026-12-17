using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace UnifiedPOS.BackgroundServices.Services;

public static class LoyaltyJobsRegistration
{
    /// <summary>Runs the daily loyalty jobs inside the API process unless <c>Loyalty:Jobs:Enabled</c> is false.</summary>
    public static IServiceCollection AddLoyaltyJobs(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<LoyaltyJobsOptions>().Bind(configuration.GetSection(LoyaltyJobsOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
        if (configuration.GetSection(LoyaltyJobsOptions.Section).Get<LoyaltyJobsOptions>()?.Enabled ?? true)
        {
            services.AddHostedService<LoyaltyJobsHostedService>();
        }
        return services;
    }
}
