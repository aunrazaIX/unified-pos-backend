namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <summary>A lot that points can be taken from.</summary>
public sealed record LotBalance(Guid LotId, int PointsRemaining, DateTimeOffset ExpiresAt, DateTimeOffset EarnedAt);

public sealed record LotTake(Guid LotId, int Points);

/// <param name="Takes">Points to take from each lot, in allocation order.</param>
/// <param name="Shortfall">Points that could not be taken because the lots ran out (BR-V05).</param>
public sealed record LotAllocation(IReadOnlyList<LotTake> Takes, int Shortfall)
{
    public int Allocated => Takes.Sum(t => t.Points);
}

/// <summary>Takes points from lots, soonest expiry first (BR-X05, BR-A01, BR-V05).</summary>
public static class LotAllocator
{
    /// <param name="lots">The customer's spendable lots. Lots with nothing remaining are ignored.</param>
    /// <param name="points">Points to take.</param>
    /// <param name="preferredLotId">
    /// A lot to take from before the others, e.g. the lot a sale earned when that sale is reversed.
    /// </param>
    public static LotAllocation Allocate(IEnumerable<LotBalance> lots, int points, Guid? preferredLotId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(points);

        var ordered = lots
            .Where(l => l.PointsRemaining > 0)
            .OrderBy(l => l.LotId == preferredLotId ? 0 : 1)
            .ThenBy(l => l.ExpiresAt)
            .ThenBy(l => l.EarnedAt)
            .ThenBy(l => l.LotId);

        var takes = new List<LotTake>();
        var left = points;
        foreach (var lot in ordered)
        {
            if (left == 0)
            {
                break;
            }
            var take = Math.Min(left, lot.PointsRemaining);
            takes.Add(new LotTake(lot.LotId, take));
            left -= take;
        }

        return new LotAllocation(takes, left);
    }
}
