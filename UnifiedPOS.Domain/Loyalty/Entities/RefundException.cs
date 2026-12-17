namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum RefundExceptionStatus
{
    Logged,
    Approved,
    Rejected,
}

/// <summary>A refund logged by a store manager and decided by an admin (BR-V02).</summary>
public sealed class RefundException
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid TransactionId { get; set; }
    public long RefundCents { get; set; }
    public required string Note { get; set; }
    public RefundExceptionStatus Status { get; set; } = RefundExceptionStatus.Logged;
    public int SuggestedReversePoints { get; set; }
    public int SuggestedRestorePoints { get; set; }
    public int? FinalReversePoints { get; set; }
    public int? FinalRestorePoints { get; set; }

    /// <summary>Points that could not be reversed because the balance was too low (BR-V05).</summary>
    public int ShortfallPoints { get; set; }

    public Guid LoggedBy { get; set; }
    public DateTimeOffset LoggedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
}
