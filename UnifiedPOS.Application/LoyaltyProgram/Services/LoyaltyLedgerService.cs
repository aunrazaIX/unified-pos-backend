using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>What a ledger entry is about. Every entry also records the lot it changed.</summary>
public sealed record EntryContext(
    LedgerEntryType Type,
    Guid? TransactionId = null,
    Guid? RaffleId = null,
    Guid? RefundExceptionId = null,
    string? Reason = null,
    Guid? CreatedBy = null);

/// <summary>
/// The only code that changes points (ledger rule 1). Each change adds a ledger entry and updates the lot it
/// touches in the caller's unit of work, so <c>lot.PointsRemaining</c> always equals the sum of that lot's entries.
/// Callers run inside <see cref="IUnitOfWork.ExecuteAsync{T}"/>, whose serializable transaction stops two point
/// changes for one customer from spending the same points twice.
/// </summary>
public sealed class LoyaltyLedgerService(IUnitOfWork uow, TimeProvider clock)
{
    /// <summary>The sum of the customer's ledger entries: the invariant check and staff views.</summary>
    public Task<int> GetBalanceAsync(Guid customerId, CancellationToken ct) =>
        uow.LoyaltyPointsRepository.SumLedgerBalanceAsync(customerId, ct);

    public Task<List<PointLot>> GetSpendableLotsAsync(Guid customerId, CancellationToken ct, bool tracked = true) =>
        uow.LoyaltyPointsRepository.ListSpendableLotsAsync(customerId, clock.GetUtcNow(), ct, tracked);

    public Task<int> GetSpendablePointsAsync(Guid customerId, CancellationToken ct) =>
        uow.LoyaltyPointsRepository.SumSpendablePointsAsync(customerId, clock.GetUtcNow(), ct);

    /// <summary>Adds points as a new lot (earn, adjustment, prize, restore) with its ledger entry.</summary>
    /// <param name="earnedAt">When the points were earned (the sale time); now if omitted.</param>
    public PointLot CreditNewLot(
        Guid customerId, int points, PointLotSource source, Guid? sourceRef, DateTimeOffset expiresAt, EntryContext entry,
        DateTimeOffset? earnedAt = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(points);
        var lot = new PointLot
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            Source = source,
            SourceRef = sourceRef,
            PointsEarned = points,
            PointsRemaining = points,
            EarnedAt = earnedAt ?? clock.GetUtcNow(),
            ExpiresAt = expiresAt,
            Status = PointLotStatus.Active,
        };
        uow.LoyaltyPointsRepository.AddLot(lot);
        AddEntry(customerId, points, lot.Id, entry);
        return lot;
    }

    /// <summary>Puts points back into the lot they were taken from (void of a redemption, BR-V01).</summary>
    public void CreditExistingLot(PointLot lot, int points, EntryContext entry)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(points);
        if (lot.PointsRemaining + points > lot.PointsEarned)
        {
            throw new InvalidOperationException($"Lot {lot.Id} can't hold more than it earned.");
        }
        lot.PointsRemaining += points;
        lot.Status = PointLotStatus.Active;
        AddEntry(lot.CustomerId, points, lot.Id, entry);
    }

    /// <summary>
    /// Takes up to <paramref name="points"/> from spendable lots, soonest expiry first, one entry per lot touched
    /// (BR-X05). Returns the shortfall instead of going negative (BR-V05); callers that must take everything check
    /// the balance first.
    /// </summary>
    public async Task<LotAllocation> DebitAsync(Guid customerId, int points, EntryContext entry, Guid? preferredLotId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(points);
        if (points == 0)
        {
            return new LotAllocation([], 0);
        }

        // The lot query reads the database: save first so it sees lots credited earlier in this unit of work.
        await uow.SaveChangesAsync(ct);
        var lots = await GetSpendableLotsAsync(customerId, ct);
        var allocation = LotAllocator.Allocate(
            lots.Select(l => new LotBalance(l.Id, l.PointsRemaining, l.ExpiresAt, l.EarnedAt)), points, preferredLotId);

        var byId = lots.ToDictionary(l => l.Id);
        foreach (var take in allocation.Takes)
        {
            var lot = byId[take.LotId];
            lot.PointsRemaining -= take.Points;
            if (lot.PointsRemaining == 0)
            {
                lot.Status = PointLotStatus.Depleted;
            }
            AddEntry(customerId, -take.Points, lot.Id, entry);
        }
        return allocation;
    }

    /// <summary>Expires what is left in a lot (BR-P02). Returns the points expired.</summary>
    public int ExpireLot(PointLot lot)
    {
        var points = lot.PointsRemaining;
        if (points > 0)
        {
            AddEntry(lot.CustomerId, -points, lot.Id, new EntryContext(LedgerEntryType.Expire));
        }
        lot.PointsRemaining = 0;
        lot.Status = PointLotStatus.Expired;
        return points;
    }

    /// <summary>Loads a member who may earn or redeem (BR-I04).</summary>
    public async Task<LoyaltyMember> GetActiveMemberAsync(Guid customerId, CancellationToken ct)
    {
        var member = await uow.LoyaltyMemberRepository.FindMemberAsync(m => m.CustomerId == customerId, ct)
            ?? throw new DomainError(ErrorCodes.CustomerNotFound, "Customer not found.");
        return member.Status == CustomerStatus.Active
            ? member
            : throw new DomainError(ErrorCodes.AccountSuspended, "This account is suspended.");
    }

    /// <summary>
    /// Checks the ledger invariants for one customer, or for everyone in the organization: each lot holds exactly the
    /// sum of its entries, only active lots hold points, and every balance equals the points in active lots.
    /// </summary>
    public async Task<IReadOnlyList<InvariantViolation>> CheckInvariantsAsync(Guid organizationId, Guid? customerId, CancellationToken ct) =>
        await uow.LoyaltyPointsRepository.FindInvariantViolationsAsync(organizationId, customerId, ct);

    private void AddEntry(Guid customerId, int points, Guid lotId, EntryContext entry) =>
        uow.LoyaltyPointsRepository.AddLedgerEntry(new LedgerEntry
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            EntryType = entry.Type,
            Points = points,
            LotId = lotId,
            TransactionId = entry.TransactionId,
            RaffleId = entry.RaffleId,
            RefundExceptionId = entry.RefundExceptionId,
            Reason = entry.Reason,
            CreatedBy = entry.CreatedBy,
            CreatedAt = clock.GetUtcNow(),
        });
}
