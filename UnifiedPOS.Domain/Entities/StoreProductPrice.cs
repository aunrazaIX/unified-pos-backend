namespace UnifiedPOS.Domain.Entities;

// Per-store price override. Rows are never deleted so the revision stays monotonic; null clears the override.
public class StoreProductPrice : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public long? PriceCents { get; set; }
    public string Currency { get; set; } = "";
    public long Revision { get; set; } = 1;
}
