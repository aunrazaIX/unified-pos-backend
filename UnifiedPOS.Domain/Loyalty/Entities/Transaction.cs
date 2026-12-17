namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum TransactionSource
{
    Simulator,
    Batch,
    Realtime,
}

public enum TransactionStatus
{
    Completed,
    Voided,
}

/// <summary>A POS sale. Amount definitions are in docs/02-business-rules.md (Earning).</summary>
public sealed class Transaction
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }

    /// <summary>The POS receipt reference; unique per store (idempotency key).</summary>
    public required string PosRef { get; set; }

    public Guid? CustomerId { get; set; }
    public TransactionSource Source { get; set; }
    public long GrossCents { get; set; }
    public long DiscountCents { get; set; }
    public long TaxCents { get; set; }
    public int PointsRedeemed { get; set; }
    public long PointsValueCents { get; set; }
    public long NetPaidCents { get; set; }
    public long EligibleCents { get; set; }
    public int PointsEarned { get; set; }
    public TransactionStatus Status { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid? CashierId { get; set; }
    public DateTimeOffset? VoidedAt { get; set; }
    public Guid? VoidedBy { get; set; }

    public List<TransactionLine> Lines { get; set; } = [];

    public long PayableBeforePointsCents => GrossCents - DiscountCents;
}
