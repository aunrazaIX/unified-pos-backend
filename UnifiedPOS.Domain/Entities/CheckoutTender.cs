namespace UnifiedPOS.Domain.Entities;

// Recorded tender for a completed local sale. Card tenders were taken on a standalone terminal;
// nothing here is processed, authorized or settled, and no card data is stored.
public class CheckoutTender : Entity
{
    public Guid CheckoutDraftId { get; set; }
    public int Sequence { get; set; }
    public string Method { get; set; } = "";
    public long AmountCents { get; set; }
    public long? CashReceivedCents { get; set; }
    public long ChangeCents { get; set; }
}
