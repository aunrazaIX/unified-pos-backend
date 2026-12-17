namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum PointLotSource
{
    Earn,
    Adjust,
    RafflePrize,
    Restore,
}

public enum PointLotStatus
{
    Active,
    Depleted,
    Expired,
}

/// <summary>
/// Points earned together that expire together (BR-E06). Customer-facing copy never says "lot".
/// <see cref="PointsRemaining"/> always equals the sum of the ledger entries that point at this lot.
/// </summary>
public sealed class PointLot
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public PointLotSource Source { get; set; }

    /// <summary>The transaction, raffle or refund exception the lot came from, if any.</summary>
    public Guid? SourceRef { get; set; }

    public int PointsEarned { get; set; }
    public int PointsRemaining { get; set; }
    public DateTimeOffset EarnedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public PointLotStatus Status { get; set; } = PointLotStatus.Active;
    public DateTimeOffset? RemindedAt { get; set; }
}
