namespace UnifiedPOS.Domain.Entities;

// Alpha cash-drawer session for one register. Separate from the legacy Shift, which is cashier-exclusive and decimal-based.
public class CashShift : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid RegisterId { get; set; }
    public string Currency { get; set; } = "";
    public Guid OpenedBy { get; set; }
    public string OpenedByName { get; set; } = "";
    public long OpeningFloatCents { get; set; }
    public long PayInsCents { get; set; }
    public long PayOutsCents { get; set; }
    public long DropsCents { get; set; }
    public DateTime? ClosedOn { get; set; }
    public Guid? ClosedBy { get; set; }
    public string? ClosedByName { get; set; }
    // Snapshot at close; open shifts compute these live.
    public long? CashSalesCents { get; set; }
    public int? SalesCount { get; set; }
    public long? ExpectedCashCents { get; set; }
    public long? CountedCashCents { get; set; }
    public long? VarianceCents { get; set; }
    public string CloseNote { get; set; } = "";
    public long Revision { get; set; } = 1;
}
