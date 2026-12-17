using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Raffle periods, their participants, and draws (BR-F04 to BR-F07). Owners and admins only.</summary>
public sealed class LoyaltyRaffleAdminService(
    IUnitOfWork uow,
    IRequestContext request,
    LoyaltyLedgerService ledger,
    LoyaltySettingsService settingsService,
    LoyaltyNotificationService notifications,
    TimeProvider clock,
    ILogger<LoyaltyRaffleAdminService> logger) : LoyaltyServiceBase(uow, request), ILoyaltyRaffleAdminService
{
    private const string MemberFallbackName = "Member";
    private const string VoucherPrefix = "RV-";

    /// <summary>Every period, newest first, with its pool and winners.</summary>
    public async Task<IReadOnlyList<RaffleSummary>> ListAsync(CancellationToken ct)
    {
        EnsureAdminRead();
        var raffles = await uow.LoyaltyProgramRepository.ListRafflesAsync(OrgId, ct);
        var pools = (await uow.LoyaltyProgramRepository.ListPoolsAsync(OrgId, ct)).ToLookup(p => p.RaffleId);
        var winners = (await uow.LoyaltyProgramRepository.ListWinnersAsync(OrgId, ct)).ToLookup(x => x.Winner.RaffleId);

        return raffles.Select(r =>
        {
            var pool = pools[r.Id].ToList();
            return new RaffleSummary(r, pool.Count, pool.Sum(p => p.Points),
                pool.Sum(p => RaffleCalculator.Entries(p.Points, r.PointsPerEntry)),
                winners[r.Id].Select(x => new RaffleWinnerSummary(x.Winner, x.Member.MemberCode, x.Member.FirstName ?? MemberFallbackName)).ToList());
        }).ToList();
    }

    /// <summary>The period's participants, most entries first, at the period's points per entry.</summary>
    public async Task<IReadOnlyList<RaffleEntrySummary>> EntriesAsync(Guid raffleId, CancellationToken ct)
    {
        EnsureAdminRead();
        var raffle = await uow.LoyaltyProgramRepository.FindRaffleAsync(OrgId, raffleId, ct, tracked: false)
            ?? throw new DomainError(ErrorCodes.NotFound, "Raffle not found.");
        var totals = await uow.LoyaltyProgramRepository.ListContributionTotalsAsync(raffleId, activeOnly: false, ct);
        var members = (await uow.LoyaltyMemberRepository.ListMembersAsync(totals.Select(t => t.CustomerId).ToList(), ct)).ToDictionary(m => m.CustomerId);

        return totals
            .Select(t => (Member: members[t.CustomerId], t.Points, Entries: RaffleCalculator.Entries(t.Points, raffle.PointsPerEntry)))
            .Select(t => new RaffleEntrySummary(t.Member, t.Points, t.Entries, t.Entries > 0 && t.Member.Status == CustomerStatus.Active))
            .OrderByDescending(e => e.Entries)
            .ThenByDescending(e => e.ExpiredPoints)
            .ThenBy(e => e.Member.MemberCode, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// BR-F04 to BR-F07: weighted draw without replacement among active members, seeded from the cryptographic RNG
    /// (stored for audit). Pays each winner and closes the period as drawn.
    /// </summary>
    public async Task<RaffleSummary> DrawAsync(Guid raffleId, CancellationToken ct)
    {
        EnsureAdmin();
        var settings = await settingsService.GetAsync(OrgId, ct);

        await uow.ExecuteAsync(async () =>
        {
            var raffle = await uow.LoyaltyProgramRepository.FindRaffleAsync(OrgId, raffleId, ct)
                ?? throw new DomainError(ErrorCodes.NotFound, "Raffle not found.");
            if (raffle.Status == RaffleStatus.Drawn)
            {
                throw new DomainError(ErrorCodes.RaffleAlreadyDrawn, "This raffle has already been drawn.");
            }
            if (raffle.Status != RaffleStatus.Closed)
            {
                throw new DomainError(ErrorCodes.RaffleNotReady, "The raffle can be drawn once its period has ended.");
            }

            var candidates = (await uow.LoyaltyProgramRepository.ListContributionTotalsAsync(raffleId, activeOnly: true, ct))
                .Select(t => new RaffleCandidate(t.CustomerId, RaffleCalculator.Entries(t.Points, raffle.PointsPerEntry)))
                .ToList();

            var seed = RaffleCalculator.NewSeed();
            var picked = RaffleCalculator.Draw(candidates, raffle.WinnersCount, seed);
            var now = clock.GetUtcNow();

            var winners = new List<RaffleWinner>();
            foreach (var candidate in picked)
            {
                winners.Add(PayWinner(raffle, candidate, settings, now));
            }
            // Winners are paid through the ledger, which reads lots from the database.
            await uow.SaveChangesAsync(ct);

            raffle.Status = RaffleStatus.Drawn;
            raffle.Seed = Convert.ToHexString(seed);
            raffle.DrawnAt = now;
            raffle.DrawnBy = ActorId;
            Audit("loyalty.raffle.draw", raffle.Id,
                reason: $"seed {raffle.Seed}, {raffle.PointsPerEntry} points per entry, {candidates.Count(c => c.Entries > 0)} candidates, " +
                    $"{candidates.Sum(c => c.Entries)} entries, winners {string.Join(",", winners.Select(w => w.CustomerId))}, payout {EnumNames.ToText(settings.RafflePrizePayout)}");

            logger.LogInformation(
                "Raffle {RaffleId} drawn by user {UserId} with seed {Seed}: {Candidates} candidates, {TotalEntries} entries at {PointsPerEntry} points each, winners {Winners}, payout {Payout}",
                raffle.Id, ActorId, raffle.Seed, candidates.Count(c => c.Entries > 0), candidates.Sum(c => c.Entries), raffle.PointsPerEntry,
                string.Join(",", winners.Select(w => w.CustomerId)), settings.RafflePrizePayout);
            return raffle.Id;
        }, ct);

        await notifications.PushPendingAsync(ct);
        return (await ListAsync(ct)).First(r => r.Raffle.Id == raffleId);
    }

    private RaffleWinner PayWinner(Raffle raffle, RaffleCandidate candidate, ProgramSettingsSnapshot settings, DateTimeOffset now)
    {
        var winner = new RaffleWinner
        {
            Id = Guid.NewGuid(),
            RaffleId = raffle.Id,
            CustomerId = candidate.CustomerId,
            Entries = candidate.Entries,
            PrizeCents = raffle.PrizeCents,
            Payout = settings.RafflePrizePayout,
        };
        var prize = CustomerText.Money(raffle.PrizeCents);
        var data = new { raffle_id = raffle.Id };

        if (winner.Payout == PrizePayout.Points)
        {
            // BR-F06: the prize as points, in a new lot with normal expiry.
            var points = RaffleCalculator.PrizePoints(raffle.PrizeCents, settings.RedeemPointsPerDollar);
            var expiresAt = ExpiryCalculator.ExpiresAt(now, settings.ExpiryDays, settings.TimeZone);
            var lot = ledger.CreditNewLot(candidate.CustomerId, points, PointLotSource.RafflePrize, raffle.Id, expiresAt,
                new EntryContext(LedgerEntryType.RafflePrize, RaffleId: raffle.Id, CreatedBy: ActorId));
            winner.LotId = lot.Id;
            notifications.Add(candidate.CustomerId, NotificationType.RaffleWin, "You won the raffle!",
                $"{CustomerText.Points(points)} ({prize}) have been added to your account. They expire on " +
                $"{CustomerText.Date(ExpiryCalculator.LocalDate(expiresAt, settings.TimeZone))}.", data);
        }
        else
        {
            winner.VoucherCode = VoucherPrefix + MemberCode.Generate()[MemberCode.Prefix.Length..];
            notifications.Add(candidate.CustomerId, NotificationType.RaffleWin, "You won the raffle!",
                $"Show code {winner.VoucherCode} at the register for {prize} off.", data);
        }

        uow.LoyaltyProgramRepository.AddWinner(winner);
        return winner;
    }
}
