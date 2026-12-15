namespace UnifiedPOS.Domain.Entities;

// A refund or void of a completed alpha sale. Immutable once written; the sale itself is never modified.
public class AlphaRefund : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid RegisterId { get; set; }
    public Guid SaleId { get; set; }
    public Guid SaleCashierId { get; set; }
    public string Kind { get; set; } = "";
    public string Currency { get; set; } = "";
    public long AmountCents { get; set; }
    public long TaxCents { get; set; }
    public string Method { get; set; } = "";
    public Guid? ShiftId { get; set; }
    public long ReceiptNumber { get; set; }
    public string Reason { get; set; } = "";
    public Guid ActorId { get; set; }
    public ICollection<AlphaRefundLine> Lines { get; set; } = [];
}

public class AlphaRefundLine : Entity
{
    public Guid RefundId { get; set; }
    public Guid SaleLineId { get; set; }
    public Guid ProductId { get; set; }
    public Guid CategoryId { get; set; }
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
    public long AmountCents { get; set; }
}
