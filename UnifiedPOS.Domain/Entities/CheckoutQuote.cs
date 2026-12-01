namespace UnifiedPOS.Domain.Entities;

// Short-lived proof that this cashier requested a quote for these exact inputs.
// No foreign keys: a quote can precede its draft and must not prevent deletion of
// unused registers/accounts. Their existence and authorization are rechecked on save.
public class CheckoutQuote : Entity
{
    public Guid DraftId { get; set; }
    public Guid CashierId { get; set; }
    public Guid RegisterId { get; set; }
    public string Fingerprint { get; set; } = "";
    public DateTime ExpiresOn { get; set; }
}
