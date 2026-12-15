namespace UnifiedPOS.Domain.Entities;

public class CheckoutDraftLine : Entity
{
    public Guid CheckoutDraftId { get; set; }
    public Guid ProductId { get; set; }
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
    public long UnitPriceCents { get; set; }
    // Snapshot of the server price at save time; a line differing from it is a cashier override.
    public long? ServerPriceCents { get; set; }
    public string PriceSource { get; set; } = "catalog";
    public string? PriceOverrideReason { get; set; }
    // Product cost snapshotted at completion; null when the product had no cost.
    public long? UnitCostCents { get; set; }
}
