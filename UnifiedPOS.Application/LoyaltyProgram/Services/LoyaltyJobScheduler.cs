using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// Decides which daily jobs are due for each organization and runs them: <c>expire_points</c> at 02:00,
/// <c>close_raffle_periods</c> at 02:30 and <c>send_expiry_reminders</c> at 10:00, in the organization's
/// <c>program.timezone</c>. The jobs are idempotent, so the one run per local day that this remembers in memory is an
/// optimization: after a restart or on a second server the jobs run again and find nothing left to do.
/// </summary>
public sealed class LoyaltyJobScheduler(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LoyaltyJobScheduler> logger)
{
    private static readonly IReadOnlyDictionary<string, TimeOnly> _schedule = new Dictionary<string, TimeOnly>
    {
        [JobNames.ExpirePoints] = new(2, 0),
        [JobNames.CloseRafflePeriods] = new(2, 30),
        [JobNames.SendExpiryReminders] = new(10, 0),
    };

    private readonly Dictionary<(Guid Organization, string Job), DateOnly> lastRun = [];

    /// <summary>Whether the job's daily time has passed in the organization's local day and it hasn't run that day yet.</summary>
    public static bool IsDue(string job, DateTimeOffset now, TimeZoneInfo timeZone, DateOnly? lastRunLocalDate)
    {
        var local = TimeZoneInfo.ConvertTime(now, timeZone);
        return _schedule.TryGetValue(job, out var at)
            && TimeOnly.FromDateTime(local.DateTime) >= at
            && lastRunLocalDate != DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>Runs every job that is due, in daily order, and returns how many ran. A failing job is logged and tried again next time.</summary>
    public async Task<int> RunDueJobsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        List<Guid> organizations;
        using (var scope = scopes.CreateScope())
        {
            organizations = await scope.ServiceProvider.GetRequiredService<LoyaltyJobRunner>().ListOrganizationsAsync(ct);
        }

        var ran = 0;
        foreach (var organizationId in organizations)
        {
            ct.ThrowIfCancellationRequested();
            ran += await RunDueJobsAsync(organizationId, now, ct);
        }
        return ran;
    }

    private async Task<int> RunDueJobsAsync(Guid organizationId, DateTimeOffset now, CancellationToken ct)
    {
        var ran = 0;
        try
        {
            using var scope = scopes.CreateScope();
            var settings = await scope.ServiceProvider.GetRequiredService<LoyaltySettingsService>().GetAsync(organizationId, ct);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, settings.TimeZone).DateTime);
            foreach (var job in JobNames.Daily)
            {
                DateOnly? previous = lastRun.TryGetValue((organizationId, job), out var ranOn) ? ranOn : null;
                if (!IsDue(job, now, settings.TimeZone, previous))
                {
                    continue;
                }
                await RunJobAsync(organizationId, job, ct);
                lastRun[(organizationId, job)] = today;
                ran++;
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // One organization's failure must not stop the others; the job is tried again at the next tick.
            logger.LogError(failure, "Scheduled loyalty jobs for organization {OrganizationId} failed", organizationId);
        }
        return ran;
    }

    private async Task RunJobAsync(Guid organizationId, string job, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<LoyaltyJobRunner>().RunAsync(organizationId, job, ct);
    }
}
