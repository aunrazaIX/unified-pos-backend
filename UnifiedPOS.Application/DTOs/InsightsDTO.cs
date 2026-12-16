using System.ComponentModel.DataAnnotations;
using UnifiedPOS.Application.Common;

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
        long RefundCents = 0, int RefundCount = 0, int VoidCount = 0, long NetSalesCents = 0, int? AverageCheckoutSeconds = null, int? ActiveRegisterMinutes = null,
        int SplitTenderCount = 0, long SplitTenderCents = 0, int UntenderedCount = 0, long UntenderedCents = 0, long UnitCount = 0,
        // Store, register and cashier rows only: the local hour of day (store zone of each sale) with the highest net sales.
        int? PeakHour = null, long? PeakHourNetSalesCents = null);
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

    public class DashboardQuery
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public Guid? StoreId { get; set; }
    }
    public record DiscountReportRow(Guid? DiscountId, string Name, string Source, string Currency, int Uses, long AmountCents,
        Guid? OrganizationId = null, Guid? StoreId = null);
    public record CurrencyDiscountTotal(string Currency, int Uses, long AmountCents);
    public record DiscountReportView(Guid OrganizationId, DateTime From, DateTime To, Guid? StoreId, DiscountReportRow[] Rows, CurrencyDiscountTotal[] Totals, int ManualApprovals);
    public record PlatformDiscountReportView(DateTime From, DateTime To, DataListResponse<DiscountReportRow> Rows,
        CurrencyDiscountTotal[] Totals, int ManualApprovals);

    public class TargetInput
    {
        [Required, RegularExpression("^(month|year)$")] public string Period { get; set; } = "month";
        // First day of the month or year, in the store (or organization UTC) calendar.
        [Required] public DateOnly? PeriodStart { get; set; }
        public Guid? StoreId { get; set; }
        [Required, RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string Currency { get; set; } = "";
        [Range(1, 10_000_000_000L)] public long TargetCents { get; set; }
        // 0 creates the target; otherwise the current revision.
        [Range(0, long.MaxValue)] public long ExpectedRevision { get; set; }
    }
    public class TargetQuery
    {
        [RegularExpression("^(month|year)$")] public string? Period { get; set; }
        public DateOnly? PeriodStart { get; set; }
        public Guid? StoreId { get; set; }
        [RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string? Currency { get; set; }
    }
    public class PlatformTargetQuery : TargetQuery
    {
        public Guid? OrganizationId { get; set; }
    }
    public record TargetView(Guid Id, Guid OrganizationId, Guid? StoreId, string Period, DateOnly PeriodStart, string Currency, long TargetCents, long Revision, DateTime UpdatedAt);
    public record TargetProgressView(string Period, DateOnly PeriodStart, DateTime From, DateTime To, string TimeZoneId, Guid? StoreId, string Currency,
        long ActualCents, long? TargetCents, long ProjectedCents, int ElapsedBasisPoints, int? AttainmentBasisPoints, int? ProjectedAttainmentBasisPoints, string Method);
    public record PlatformTargetProgressView(Guid TargetId, Guid OrganizationId, Guid? StoreId, string Period, DateOnly PeriodStart,
        string Currency, string TimeZoneId, DateTime From, DateTime To, long ActualCents, long TargetCents,
        long ProjectedCents, int ElapsedBasisPoints, int AttainmentBasisPoints, int ProjectedAttainmentBasisPoints);

    public class OverviewQuery
    {
        [Required, RegularExpression("^(today|week|month|year)$")] public string Period { get; set; } = "today";
        public Guid? StoreId { get; set; }
        [RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string? Currency { get; set; }
    }
    public record Comparison(long Current, long Previous, int? ChangeBasisPoints);
    public record SeriesPoint(string Key, long CurrentCents, long PreviousCents);
    public record CategoryShare(Guid? CategoryId, string Name, long AmountCents, int ShareBasisPoints, long PreviousAmountCents = 0, int? ChangeBasisPoints = null);
    public record StoreRank(Guid StoreId, string Name, long NetSalesCents, int Transactions, long AverageBasketCents, int? GrowthBasisPoints);
    public record OverviewView(string Period, string Currency, string TimeZoneId, Guid? StoreId, DateTime From, DateTime To, DateTime PreviousFrom, DateTime PreviousTo,
        Comparison NetSalesCents, Comparison Transactions, Comparison AverageBasketCents, SeriesPoint[] Series, long[] Hourly, CategoryShare[] Categories, StoreRank[] StoreRanking, DateTime GeneratedAt);

    public class ActivityQuery : OverviewQuery
    {
        public Guid? OrganizationId { get; set; }
    }
    public record ActivityCurrencyView(string Currency, Comparison NetSalesCents, Comparison RefundCents, Comparison Transactions,
        Comparison AverageBasketCents, SeriesPoint[] Series, CategoryShare[] Categories, StoreRank[] StoreRanking,
        long? FinanceCents, long? LoyaltyPoints);
    public record ActivityDashboardView(string Period, string TimeZoneId, Guid? OrganizationId, Guid? StoreId,
        DateTime From, DateTime To, DateTime PreviousFrom, DateTime PreviousTo, ActivityCurrencyView[] Currencies, DateTime GeneratedAt);

    public class PlatformDirectoryQuery
    {
        public Guid? OrganizationId { get; set; }
        public Guid? StoreId { get; set; }
        public Guid? RegisterId { get; set; }
        public Guid? CashierId { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        [RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string? Currency { get; set; }
    }
    public class PlatformReportQuery : ReportQuery
    {
        public Guid? OrganizationId { get; set; }
        [RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string? Currency { get; set; }
    }
    public record PlatformSalesReportRow(Guid OrganizationId, Guid StoreId, SalesReportRow Report);
    public record PlatformSalesReportView(DateTime From, DateTime To, string GroupBy, string TimeZoneId,
        DataListResponse<PlatformSalesReportRow> Rows, SalesReportRow[] Totals);
    public record PlatformTopProductRow(Guid OrganizationId, Guid StoreId, Guid ProductId, string Name, string Sku,
        string Currency, long Quantity, long AmountCents);
    public record PlatformTopProductsView(DateTime From, DateTime To, DataListResponse<PlatformTopProductRow> Rows);

    public record TopCustomer(Guid CustomerId, string Name, string Currency, int SalesCount, long AmountCents,
        Guid? OrganizationId = null, Guid? StoreId = null);
    public record CustomerReportView(DateTime From, DateTime To, Guid? StoreId, int IdentifiedSalesCount, int AnonymousSalesCount, int NewCustomers, int ReturningCustomers, TopCustomer[] TopCustomers);
    public record PlatformCustomerReportView(DateTime From, DateTime To, int IdentifiedSalesCount, int AnonymousSalesCount,
        int NewCustomers, int ReturningCustomers, DataListResponse<TopCustomer> TopCustomers);

    public class ExceptionQuery
    {
        [RegularExpression("^(open)$")] public string Status { get; set; } = "open";
        public Guid? StoreId { get; set; }
        [Range(1, 31)] public int Days { get; set; } = 7;
    }
    public class PlatformExceptionQuery : ExceptionQuery
    {
        public Guid? OrganizationId { get; set; }
        [RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string? Currency { get; set; }
    }
    public record ExceptionItem(string Kind, Guid Id, string Title, string Detail, Guid? StoreId, long? AmountCents, string? Currency, DateTime CreatedAt, Guid EntityId);
    public record PlatformExceptionItem(string Kind, Guid Id, Guid OrganizationId, Guid StoreId,
        string Title, string Detail, long? AmountCents, string? Currency, DateTime CreatedAt, Guid EntityId);

    public record RegisterHealth(Guid RegisterId, string Name, bool IsActive, bool Online, DateTime? LastSeenAt, string ReceiptPrinter, string Scanner, string CardTerminalLabel);
    public record IntegrationStatus(string Name, string Status);
    public record StoreHealthView(Guid StoreId, DateTime GeneratedAt, DateTime? LastSaleAt, int OpenShifts, RegisterHealth[] Registers, IntegrationStatus[] Integrations);

    public record ManualDiscountOption(Guid Id, string Name, long Revision, string Type, int? BasisPoints, long? AmountMinor, string Currency);

    // Raw aggregates projected by the repository before labels are attached.
    public record ReportScope(Guid OrganizationId, Guid? StoreId, Guid? RegisterId, Guid? CashierId, DateTime From, DateTime To,
        bool IncludeIdentifiers = false);
    // Sales grouping keys: "slot" (UTC quarter-hour start), store, register, cashier, category or total.
    public record SalesBucket(string Currency, string Key, int TransactionCount, long TotalCents, long SubtotalCents, long TaxCents, long CashCents, long CardCents,
        long? DiscountCents, int? DiscountedSalesCount, long CostCents, int LineCount, int UncostedLineCount, long CheckoutSecondsTotal, int TimedSalesCount,
        Guid? OrganizationId = null, Guid? StoreId = null, int SplitTenderCount = 0, long SplitTenderCents = 0, int UntenderedCount = 0, long UntenderedCents = 0, long UnitCount = 0);
    // Completed sales and refunds per UTC quarter-hour slot, entity key and store, so local hours can use each store's zone.
    public record HourlyNetBucket(string Currency, string Key, Guid OrganizationId, Guid StoreId, string Slot, long SalesCents, int SalesCount, long RefundCents);
    public record RefundBucket(string Currency, string Key, long AmountCents, int RefundCount, int VoidCount, Guid? OrganizationId = null, Guid? StoreId = null);
    public record OnlineSpan(Guid RegisterId, DateTime StartedOn, DateTime LastSeenOn);
    public record StockCounts(int Low, int Out);
}
