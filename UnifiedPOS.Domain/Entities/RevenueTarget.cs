namespace UnifiedPOS.Domain.Entities;

// Revenue goal for one calendar month or year, organization-wide (StoreId null) or for one store, in one currency.
public class RevenueTarget : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid? StoreId { get; set; }
    public string Period { get; set; } = "";
    public DateOnly PeriodStart { get; set; }
    public string Currency { get; set; } = "";
    public long TargetCents { get; set; }
    public long Revision { get; set; } = 1;
}
