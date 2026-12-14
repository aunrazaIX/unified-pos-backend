namespace UnifiedPOS.Domain.Entities;

// A manager's short-lived permission for one draft to exceed the cashier manual-discount limit.
public class DiscountApproval : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid RegisterId { get; set; }
    public Guid DraftId { get; set; }
    public Guid ApprovedBy { get; set; }
    public int MaxBasisPoints { get; set; }
    public string Reason { get; set; } = "";
    public DateTime ExpiresOn { get; set; }
    public DateTime? UsedOn { get; set; }
}
