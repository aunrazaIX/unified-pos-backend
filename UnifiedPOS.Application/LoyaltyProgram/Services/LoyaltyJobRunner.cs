using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Runs a daily job by name for one organization. The jobs are idempotent, so running one early or twice is safe.</summary>
public sealed class LoyaltyJobRunner(
    IUnitOfWork uow,
    LoyaltyExpiryService expiry,
    LoyaltyRafflePeriodService raffles,
    TimeProvider clock,
    ILogger<LoyaltyJobRunner> logger)
{
    public async Task<JobRunResult> RunAsync(Guid organizationId, string name, CancellationToken ct)
    {
        var ranAt = clock.GetUtcNow();
        logger.LogInformation("Running job {Job} for organization {OrganizationId} at {Now:O}", name, organizationId, ranAt);
        return name switch
        {
            JobNames.ExpirePoints => new(name, ranAt, await expiry.ExpireDueLotsAsync(organizationId, ct), null, null),
            JobNames.SendExpiryReminders => new(name, ranAt, null, await expiry.SendRemindersAsync(organizationId, ct), null),
            JobNames.CloseRafflePeriods => new(name, ranAt, null, null, await raffles.RollPeriodsAsync(organizationId, ct)),
            _ => throw new DomainError(ErrorCodes.NotFound, $"Unknown job '{name}'. Jobs: {string.Join(", ", JobNames.Daily)}."),
        };
    }

    /// <summary>The organizations the scheduled jobs run for: those with loyalty members.</summary>
    public Task<List<Guid>> ListOrganizationsAsync(CancellationToken ct) => uow.LoyaltyMemberRepository.ListOrganizationIdsAsync(ct);
}
