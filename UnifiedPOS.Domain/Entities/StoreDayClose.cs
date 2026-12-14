namespace UnifiedPOS.Domain.Entities;

// Immutable Z report for one store business day. Totals are kept per currency and never summed across currencies.
public class StoreDayClose : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public string TimeZoneId { get; set; } = "UTC";
    public DateTime WindowStartUtc { get; set; }
    public DateTime WindowEndUtc { get; set; }
    public Guid ClosedBy { get; set; }
    public string ClosedByName { get; set; } = "";
    public int ShiftCount { get; set; }
    public long ShiftVarianceCents { get; set; }
    public string Note { get; set; } = "";
    public ICollection<StoreDayCloseTotal> Totals { get; set; } = [];
}

public class StoreDayCloseTotal : Entity
{
    public Guid DayCloseId { get; set; }
    public string Currency { get; set; } = "";
    public int SalesCount { get; set; }
    public long TotalCents { get; set; }
    public long TaxCents { get; set; }
    public long CashCents { get; set; }
    public long CardCents { get; set; }
}
