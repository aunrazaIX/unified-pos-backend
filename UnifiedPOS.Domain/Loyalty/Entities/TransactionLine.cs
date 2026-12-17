namespace UnifiedPOS.Domain.Loyalty.Entities;

public sealed class TransactionLine
{
    public Guid Id { get; set; }
    public Guid TransactionId { get; set; }
    public required string Sku { get; set; }
    public required string Description { get; set; }

    /// <summary>Reporting category, e.g. <c>fuel</c>, <c>snacks</c>.</summary>
    public required string Category { get; set; }

    /// <summary>Units, or gallons for fuel (up to 3 decimals).</summary>
    public decimal Qty { get; set; }

    public long UnitPriceCents { get; set; }
    public long LineTotalCents { get; set; }
}
