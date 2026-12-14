namespace UnifiedPOS.Domain.Entities;

// Snapshot of a discount applied to a draft; frozen with the sale on completion.
public class CheckoutDraftDiscount : Entity
{
    public Guid CheckoutDraftId { get; set; }
    public Guid? DiscountId { get; set; }
    public long? DiscountRevision { get; set; }
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public long AmountCents { get; set; }
    public string? Reason { get; set; }
    public Guid? ApprovalId { get; set; }
}
