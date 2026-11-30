namespace UnifiedPOS.Domain.Entities;

public class CheckoutDraftLine : Entity
{
    public Guid CheckoutDraftId { get; set; }
    public Guid ProductId { get; set; }
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
    public long UnitPriceCents { get; set; }
}
