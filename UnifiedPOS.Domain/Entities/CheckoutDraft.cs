namespace UnifiedPOS.Domain.Entities;

// Separate from inventory-backed legacy carts: this records local entered-price estimates.
public class CheckoutDraft : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid RegisterId { get; set; }
    public Guid CashierId { get; set; }
    public string Currency { get; set; } = "";
    public string CashierName { get; set; } = "";
    public string RegisterName { get; set; } = "";
    public bool TaxEnabled { get; set; }
    public int TaxRateBasisPoints { get; set; }
    public UnifiedPOS.Domain.Enums.TaxMode TaxMode { get; set; }
    public long AppliedTaxConfigurationRevision { get; set; }
    public long SubtotalCents { get; set; }
    public long TaxAmountCents { get; set; }
    public long TotalCents { get; set; }
    public long PlannedCashCents { get; set; }
    public long PlannedCardCents { get; set; }
    public long Revision { get; set; } = 1;
    public DateTime? DeletedOn { get; set; }
    public DateTime? CompletedOn { get; set; }
    public string PaymentStatus { get; set; } = "not-processed";
    public long ChangeDueCents { get; set; }
    public long DiscountCents { get; set; }
    // Reporting aggregates fixed at completion so reports sum them without per-line subqueries.
    public long CostCents { get; set; }
    public int UncostedLineCount { get; set; }
    public int LineCount { get; set; }
    public int? CheckoutSeconds { get; set; }
    public Guid? ShiftId { get; set; }
    public Guid? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public long? ReceiptNumber { get; set; }
    public ICollection<CheckoutDraftLine> Lines { get; set; } = [];
    public ICollection<CheckoutTender> Tenders { get; set; } = [];
    public ICollection<CheckoutDraftDiscount> Discounts { get; set; } = [];
}
