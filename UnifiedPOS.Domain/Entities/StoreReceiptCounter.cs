namespace UnifiedPOS.Domain.Entities;

// Per-store receipt sequence, kept off Location so receipt allocation never conflicts with store edits.
public class StoreReceiptCounter : Entity
{
    public Guid StoreId { get; set; }
    public long LastNumber { get; set; }
}
