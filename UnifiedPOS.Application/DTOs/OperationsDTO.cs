using System.ComponentModel.DataAnnotations;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.DTOs;

// Alpha cash drawer, day close and receipt contracts. Amounts are integer minor units of one currency.
public static class OperationsDTO
{
    public const long MaximumMinor = 10_000_000_000L;

    public class OpenShiftInput { [Range(0, MaximumMinor)] public long OpeningFloatCents { get; set; } }
    public class CashMovementInput
    {
        [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; }
        [Required, RegularExpression("^(pay-in|pay-out|drop)$")] public string Type { get; set; } = "";
        [Range(1, MaximumMinor)] public long AmountCents { get; set; }
        [Required, StringLength(200, MinimumLength = 1)] public string Reason { get; set; } = "";
    }
    public class CloseShiftInput
    {
        [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; }
        [Range(0, MaximumMinor)] public long CountedCashCents { get; set; }
        [StringLength(500)] public string Note { get; set; } = "";
    }
    public class ShiftQuery
    {
        [RegularExpression("^(open|closed)$")] public string? Status { get; set; }
        public Guid? RegisterId { get; set; }
    }
    public record ShiftView(Guid Id, Guid OrganizationId, Guid StoreId, Guid RegisterId, string Currency, string Status,
        Guid OpenedBy, string OpenedByName, DateTime OpenedAt, long OpeningFloatCents, int SalesCount, long CashSalesCents,
        long PayInsCents, long PayOutsCents, long DropsCents, long ExpectedCashCents, long? CountedCashCents, long? VarianceCents,
        DateTime? ClosedAt, Guid? ClosedBy, string? ClosedByName, string CloseNote, long Revision);
    public record CashMovementView(Guid Id, Guid ShiftId, string Type, long AmountCents, string Reason, Guid ActorId, string ActorName, DateTime CreatedAt);

    public class DayCloseInput
    {
        [Required] public DateOnly? BusinessDate { get; set; }
        [StringLength(500)] public string Note { get; set; } = "";
    }
    public record DayCloseTotalView(string Currency, int SalesCount, long TotalCents, long TaxCents, long CashCents, long CardCents);
    public record DayCloseView(Guid Id, Guid StoreId, DateOnly BusinessDate, string TimeZoneId, DateTime WindowStartUtc, DateTime WindowEndUtc,
        Guid ClosedBy, string ClosedByName, DateTime ClosedAt, int ShiftCount, long ShiftVarianceCents, string Note, DayCloseTotalView[] Totals);

    public class ReceiptSettingsInput
    {
        [Range(0, long.MaxValue)] public long ExpectedRevision { get; set; }
        [StringLength(500)] public string Header { get; set; } = "";
        [StringLength(500)] public string Footer { get; set; } = "";
        public bool ShowTaxBreakdown { get; set; } = true;
    }
    public record ReceiptSettingsView(Guid StoreId, string Header, string Footer, bool ShowTaxBreakdown, long Revision);
    public record ReceiptStoreView(Guid StoreId, string Name, string Address, string City, string Region, string PostalCode, string Country, string Header, string Footer);
    public record ReceiptLineView(Guid ProductId, string Name, string Sku, int Quantity, long UnitPriceCents, long LineTotalCents, string PriceSource);
    public record ReceiptView(Guid SaleId, long? ReceiptNumber, ReceiptStoreView Store, DateTime CompletedAt, string TimeZoneId, string CashierName, string RegisterName,
        string Currency, ReceiptLineView[] Lines, long SubtotalCents, long? TaxAmountCents, bool TaxEnabled, int TaxRateBasisPoints, TaxMode TaxMode, long TotalCents,
        TenderView[] Tenders, long ChangeDueCents, string PaymentStatus, string Notice, string? CustomerName = null, long DiscountCents = 0, AlphaDTO.AppliedDiscountView[]? Discounts = null);

    // Aggregates projected by the repository.
    public record ShiftSales(Guid ShiftId, int SalesCount, long CashSalesCents);
    public record CurrencyTotals(string Currency, int SalesCount, long TotalCents, long TaxCents, long CashCents, long CardCents);
}
