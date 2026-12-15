using System.ComponentModel.DataAnnotations;

namespace UnifiedPOS.Application.DTOs;

// Alpha stock, register device and reporting contracts. Money is integer minor units, grouped per currency.
public static class InsightsDTO
{
    public const int MaximumStockDelta = 1_000_000;
    public const int MaximumReorderLevel = 1_000_000;

    public class StockQuery { public bool LowStockOnly { get; set; } }
    public class StockAdjustmentInput
    {
        public Guid ProductId { get; set; }
        [Range(-MaximumStockDelta, MaximumStockDelta)] public int QuantityDelta { get; set; }
        [Required, RegularExpression("^(received|damaged|count|other)$")] public string Reason { get; set; } = "";
        [StringLength(500)] public string Note { get; set; } = "";
    }
    public class ReorderLevelInput { [Range(0, MaximumReorderLevel)] public int ReorderLevel { get; set; } }
    public class StockMovementQuery { public Guid? ProductId { get; set; } }
    public record StockView(Guid ProductId, string Name, string Sku, string? Barcode, decimal OnHand, int ReorderLevel, string Status, DateTime? UpdatedAt);
    public record StockMovementView(Guid Id, Guid ProductId, decimal QuantityDelta, decimal ResultingOnHand, string Reason, string Note, Guid ActorId, Guid? SaleId, DateTime CreatedAt);
    public record CatalogSummaryView(Guid OrganizationId, Guid? StoreId, int TotalProducts, int PendingProducts, int SyncedProducts, int UnpricedProducts, int LowStockProducts, int OutOfStockProducts);

    public class RegisterDevicesInput
    {
        [StringLength(100)] public string ReceiptPrinter { get; set; } = "";
        [StringLength(100)] public string Scanner { get; set; } = "";
        [StringLength(100)] public string CardTerminalLabel { get; set; } = "";
    }
    public record HeartbeatView(Guid RegisterId, DateTime LastSeenAt, bool Online);

    public class ReportQuery
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public Guid? StoreId { get; set; }
        public Guid? RegisterId { get; set; }
        public Guid? CashierId { get; set; }
        [RegularExpression("^(day|hour|store|register|cashier|category)$")] public string GroupBy { get; set; } = "day";
        [Range(1, 50)] public int Limit { get; set; } = 10;
    }
    // Null means unknown or not applicable for this grouping, never zero by assumption.
    public record SalesReportRow(string Key, string Label, string Currency, int TransactionCount, long TotalCents, long SubtotalCents, long TaxCents, long CashCents, long CardCents, long AverageBasketCents,
        long? DiscountCents = null, int? DiscountedSalesCount = null, long? CostCents = null, long? GrossMarginCents = null, int? CostCoverageBasisPoints = null,
        long RefundCents = 0, int RefundCount = 0, int VoidCount = 0, long NetSalesCents = 0, int? AverageCheckoutSeconds = null, int? ActiveRegisterMinutes = null);
    public record SalesReportView(Guid OrganizationId, DateTime From, DateTime To, string GroupBy, SalesReportRow[] Rows, SalesReportRow[] Totals, string TimeZoneId = "UTC");
    public record TopProductRow(Guid ProductId, string Name, string Sku, string Currency, long Quantity, long AmountCents);
    public record TopProductsView(Guid OrganizationId, DateTime From, DateTime To, TopProductRow[] Rows);
    public record CurrencyAmount(string Currency, int Count, long TotalCents);
    public record StoreSummaryView(Guid StoreId, string TimeZoneId, DateOnly BusinessDate, CurrencyAmount[] TodaySales, int OpenDrafts, int OpenShifts,
        int Registers, int RegistersOnline, int LowStockProducts, int OutOfStockProducts);
    public record PlatformOrganizationSummary(Guid OrganizationId, string Name, string Currency, int Stores, int Registers, CurrencyAmount[] TodaySales);
    public record CsvFile(byte[] Content, string FileName);

    public class AuditEventQuery
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public Guid? StoreId { get; set; }
        public Guid? ActorId { get; set; }
        public Guid? EntityId { get; set; }
        // Prefix match, e.g. "Alpha.Discount".
        [StringLength(100)] public string? Action { get; set; }
    }
    public record AuditEventView(Guid Id, string Action, Guid EntityId, Guid? StoreId, Guid ActorId, string ActorName, string? Reason, DateTime CreatedAt);

    // Raw aggregates projected by the repository before labels are attached.
    public record ReportScope(Guid OrganizationId, Guid? StoreId, Guid? RegisterId, Guid? CashierId, DateTime From, DateTime To);
    // Sales grouping keys: "slot" (UTC quarter-hour start), store, register, cashier, category or total.
    public record SalesBucket(string Currency, string Key, int TransactionCount, long TotalCents, long SubtotalCents, long TaxCents, long CashCents, long CardCents,
        long? DiscountCents, int? DiscountedSalesCount, long CostCents, int LineCount, int UncostedLineCount, long CheckoutSecondsTotal, int TimedSalesCount);
    public record RefundBucket(string Currency, string Key, long AmountCents, int RefundCount, int VoidCount);
    public record OnlineSpan(Guid RegisterId, DateTime StartedOn, DateTime LastSeenOn);
    public record StockCounts(int Low, int Out);
}
