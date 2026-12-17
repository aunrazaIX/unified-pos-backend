using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnifiedPOS.Application.LoyaltyProgram.Services;

namespace UnifiedPOS.BackgroundServices.Services;

/// <summary>Wakes up regularly and lets <see cref="LoyaltyJobScheduler"/> run the loyalty jobs that are due.</summary>
public sealed class LoyaltyJobsHostedService(
    LoyaltyJobScheduler scheduler,
    IOptions<LoyaltyJobsOptions> options,
    ILogger<LoyaltyJobsHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(options.Value.PollMinutes);
        logger.LogInformation("Loyalty jobs scheduler started, checking every {Interval}", interval);
        using var timer = new PeriodicTimer(interval);
        try
        {
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Loyalty jobs scheduler stopped");
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            var ran = await scheduler.RunDueJobsAsync(ct);
            if (ran > 0)
            {
                logger.LogInformation("Ran {Count} scheduled loyalty jobs", ran);
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // A failed check must never stop the host; the next tick tries again.
            logger.LogError(failure, "Checking the scheduled loyalty jobs failed");
        }
    }
}
