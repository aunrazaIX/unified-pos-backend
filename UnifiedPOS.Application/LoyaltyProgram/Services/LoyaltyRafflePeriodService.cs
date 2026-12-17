using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Rules;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// Raffle periods of one organization and the expired points credited to them (BR-F01 to BR-F03). Used by the daily
/// jobs, so it takes the organization instead of reading it from a request. Callers run inside a unit of work.
/// </summary>
public sealed class LoyaltyRafflePeriodService(IUnitOfWork uow, LoyaltySettingsService settingsService, TimeProvider clock, ILogger<LoyaltyRafflePeriodService> logger)
{
    /// <summary>
    /// Job <c>close_raffle_periods</c>: closes open periods that have ended and makes sure the current period exists.
    /// Safe to run any number of times.
    /// </summary>
    public Task<RollPeriodsResult> RollPeriodsAsync(Guid organizationId, CancellationToken ct) =>
        uow.ExecuteAsync(async () =>
        {
            var settings = await settingsService.GetAsync(organizationId, ct);
            var today = ExpiryCalculator.LocalDate(clock.GetUtcNow(), settings.TimeZone);

            var ended = await uow.LoyaltyProgramRepository.ListEndedOpenRafflesAsync(organizationId, today, ct);
            foreach (var raffle in ended)
            {
                raffle.Status = RaffleStatus.Closed;
                logger.LogInformation("Raffle {RaffleId} for {PeriodStart}..{PeriodEnd} closed", raffle.Id, raffle.PeriodStart, raffle.PeriodEnd);
            }
            var current = await GetOrCreateForDateAsync(organizationId, today, settings, ct);
            return new RollPeriodsResult(ended.Count, current);
        }, ct);

    /// <summary>
    /// BR-F02: credits a lot's expired points to the period containing its local expiry date. If that period was
    /// already drawn (the expiry job ran late), the points go to the current period instead.
    /// </summary>
    public async Task<Raffle> AddContributionAsync(Guid organizationId, PointLot lot, int expiredPoints, ProgramSettingsSnapshot settings, CancellationToken ct)
    {
        var raffle = await GetOrCreateForDateAsync(organizationId, ExpiryCalculator.LocalDate(lot.ExpiresAt, settings.TimeZone), settings, ct);
        if (raffle.Status == RaffleStatus.Drawn)
        {
            var late = raffle;
            raffle = await GetOrCreateForDateAsync(organizationId, ExpiryCalculator.LocalDate(clock.GetUtcNow(), settings.TimeZone), settings, ct);
            logger.LogWarning("Lot {LotId} expired into drawn raffle {DrawnRaffleId}; credited to {RaffleId} instead", lot.Id, late.Id, raffle.Id);
        }

        uow.LoyaltyProgramRepository.AddContribution(new RaffleContribution
        {
            Id = Guid.NewGuid(),
            RaffleId = raffle.Id,
            CustomerId = lot.CustomerId,
            LotId = lot.Id,
            ExpiredPoints = expiredPoints,
            CreatedAt = clock.GetUtcNow(),
        });
        return raffle;
    }

    private async Task<Raffle> GetOrCreateForDateAsync(Guid organizationId, DateOnly date, ProgramSettingsSnapshot settings, CancellationToken ct)
    {
        var existing = await uow.LoyaltyProgramRepository.FindRaffleCoveringAsync(organizationId, date, ct);
        if (existing is not null)
        {
            return existing;
        }

        // After a frequency change the new period fits between its neighbours (changes apply to future periods only).
        var previousEnd = await uow.LoyaltyProgramRepository.LatestPeriodEndBeforeAsync(organizationId, date, ct);
        var nextStart = await uow.LoyaltyProgramRepository.EarliestPeriodStartAfterAsync(organizationId, date, ct);
        var period = RaffleCalculator.PeriodContaining(date, settings.RaffleFrequency, previousEnd, nextStart);

        var raffle = new Raffle
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            PeriodStart = period.Start,
            PeriodEnd = period.End,
            Frequency = settings.RaffleFrequency,
            Status = RaffleStatus.Open,
            PrizeCents = settings.RafflePrizeCents,
            WinnersCount = settings.RaffleWinnersPerDraw,
            PointsPerEntry = settings.RafflePointsPerEntry,
        };
        uow.LoyaltyProgramRepository.AddRaffle(raffle);
        // Saved at once so the next lookup in this unit of work finds it.
        await uow.SaveChangesAsync(ct);

        logger.LogInformation(
            "Raffle {RaffleId} opened for {PeriodStart}..{PeriodEnd} ({Frequency}, prize {PrizeCents}c x {Winners}, {PointsPerEntry} points per entry)",
            raffle.Id, raffle.PeriodStart, raffle.PeriodEnd, raffle.Frequency, raffle.PrizeCents, raffle.WinnersCount, raffle.PointsPerEntry);
        return raffle;
    }
}
