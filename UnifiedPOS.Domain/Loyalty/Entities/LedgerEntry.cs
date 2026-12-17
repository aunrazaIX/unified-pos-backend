namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum LedgerEntryType
{
    Earn,
    Redeem,
    Expire,
    Adjust,
    Reversal,
    RafflePrize,
}

/// <summary>
/// One signed change to a customer's points. Insert only: never updated or deleted (CLAUDE.md rule 1).
/// A customer's balance is the sum of their entries.
/// </summary>
public sealed class LedgerEntry
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public LedgerEntryType EntryType { get; set; }
    public int Points { get; set; }
    public Guid? LotId { get; set; }
    public Guid? TransactionId { get; set; }
    public Guid? RaffleId { get; set; }
    public Guid? RefundExceptionId { get; set; }
    public string? Reason { get; set; }

    /// <summary>The staff user who caused the entry; null for the customer's own activity and jobs.</summary>
    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
