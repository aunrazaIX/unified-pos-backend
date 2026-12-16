using System.ComponentModel.DataAnnotations;
using UnifiedPOS.Domain.Enums;

namespace UnifiedPOS.Application.DTOs;

public static class AlphaDTO
{
    public record Envelope<T>(bool Success, T Data, string Message);
    public class OrganizationInput
    {
        [Required, StringLength(160)] public string Name { get; set; } = "";
        [Required, RegularExpression("^[A-Z]{3}$")] public string Currency { get; set; } = "PKR";
    }
    public class AccountInput
    {
        [StringLength(100)] public string Name { get; set; } = "";
        [Required, StringLength(100, MinimumLength = 3)] public string UserName { get; set; } = "";
        [Required, StringLength(UnifiedPOS.Application.Common.PasswordPolicy.MaximumLength, MinimumLength = UnifiedPOS.Application.Common.PasswordPolicy.MinimumLength)] public string Password { get; set; } = "";
        [EnumDataType(typeof(UserRole))] public UserRole Role { get; set; }
        [Required, MaxLength(100)] public Guid[] StoreIds { get; set; } = [];
        [Required, MaxLength(100)] public Guid[] RegisterIds { get; set; } = [];
    }
    public class RegisterCashiersInput { [Required, MaxLength(100)] public Guid[] CashierIds { get; set; } = []; }
    public class AssignmentInput
    {
        [Required, MaxLength(100)] public Guid[] StoreIds { get; set; } = [];
        [Required, MaxLength(100)] public Guid[] RegisterIds { get; set; } = [];
    }
    public class SelectStoreInput { public Guid StoreId { get; set; } }
    public class ProductInput
    {
        [Range(0, 10000000000L)] public long? InitialPriceCents { get; set; }
        [StringLength(3)] public string? InitialPriceCurrency { get; set; }
        public Guid? RegisterId { get; set; }
        public Guid StoreId { get; set; }
        [Required, StringLength(160)] public string Name { get; set; } = "";
        [Required, StringLength(64), RegularExpression("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")] public string Sku { get; set; } = "";
        [StringLength(64), RegularExpression("^[A-Za-z0-9-]{0,64}$")] public string? Barcode { get; set; }
        [Required, StringLength(100)] public string Category { get; set; } = "";
        [StringLength(1000)] public string Description { get; set; } = "";
        [Required, MaxLength(100)] public Guid[] ConfirmedSimilarIds { get; set; } = [];
    }
    public class DraftLineInput
    {
        public Guid ProductId { get; set; }
        [Range(1, 999)] public int Quantity { get; set; }
        // Omit to charge the server price; a different value is a cashier override and needs a reason.
        [Range(0, 10000000000L)] public long? UnitPriceCents { get; set; }
        [StringLength(200)] public string? PriceOverrideReason { get; set; }
    }
    public class DuplicateQuery
    {
        [StringLength(200)] public string? Name { get; set; }
        [StringLength(64)] public string? Sku { get; set; }
        [StringLength(64)] public string? Barcode { get; set; }
    }
    public record DuplicateMatchView(Guid Id, string Name, string Sku, string? Barcode, Guid? MergedIntoId);
    // blocksCreate: an exact SKU/barcode/normalized-name match makes product creation return 409; similar matches must be listed in confirmedSimilarIds.
    public record DuplicateCheckView(DuplicateMatchView[] Exact, DuplicateMatchView[] Similar, bool BlocksCreate);
    public class CustomerInput
    {
        [Required, StringLength(160, MinimumLength = 1)] public string Name { get; set; } = "";
        [StringLength(20), RegularExpression(@"^\+?[0-9][0-9 ()-]{4,19}$")] public string? Phone { get; set; }
        [StringLength(254), EmailAddress] public string? Email { get; set; }
        [StringLength(1000)] public string Notes { get; set; } = "";
    }
    public class CustomerUpdateInput : CustomerInput { [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; } }
    public record CustomerView(Guid Id, Guid OrganizationId, string Name, string? Phone, string? Email, string Notes, long Revision, DateTime CreatedAt, DateTime UpdatedAt);
    public class ProductUpdateInput
    {
        [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; }
        [Required, StringLength(160)] public string Name { get; set; } = "";
        [Required, StringLength(100)] public string Category { get; set; } = "";
        [StringLength(1000)] public string Description { get; set; } = "";
        [Range(0, 10000000000L)] public long? PriceCents { get; set; }
        [Required, RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string Currency { get; set; } = "";
        public bool IsActive { get; set; } = true;
        // Owner/Admin only. Omitted (null) keeps the current cost so older clients never erase it; clearCost removes it.
        [Range(0, 10000000000L)] public long? CostCents { get; set; }
        public bool ClearCost { get; set; }
    }
    public class StoreProductPriceInput
    {
        [Range(0, long.MaxValue)] public long ExpectedRevision { get; set; }
        // Null clears the override so the catalog price applies.
        [Range(0, 10000000000L)] public long? PriceCents { get; set; }
        [Required, RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string Currency { get; set; } = "";
    }
    public class QuoteInput
    {
        public Guid RegisterId { get; set; }
        [Required, RegularExpression("^(PKR|USD|EUR|GBP|AED|CAD|AUD)$")] public string Currency { get; set; } = "";
        [Required, MinLength(1), MaxLength(100)] public DraftLineInput[] Lines { get; set; } = [];
        [Range(0, long.MaxValue)] public long ExpectedRevision { get; set; }
        // Optional customer of the same organization; the name is snapshotted on save.
        public Guid? CustomerId { get; set; }
        // Applies an active coupon-method discount; matching ignores case.
        [StringLength(64)] public string? CouponCode { get; set; }
        // Applies an active manual-method discount the cashier selected.
        public Guid? DiscountId { get; set; }
        public ManualDiscountInput? ManualDiscount { get; set; }
    }
    public class ManualDiscountInput
    {
        // Exactly one of AmountCents or BasisPoints.
        [Range(1, 10_000_000_000)] public long? AmountCents { get; set; }
        [Range(1, 10000)] public int? BasisPoints { get; set; }
        [Required, StringLength(200, MinimumLength = 3)] public string Reason { get; set; } = "";
        public Guid? ApprovalId { get; set; }
    }
    public class DiscountApprovalInput
    {
        public Guid RegisterId { get; set; }
        [Range(1, 10000)] public int MaxBasisPoints { get; set; }
        [Required, StringLength(200, MinimumLength = 3)] public string Reason { get; set; } = "";
    }
    public class DiscountSettingsInput
    {
        [Range(0, 10000)] public int CashierManualDiscountLimitBasisPoints { get; set; }
        [Range(0, long.MaxValue)] public long ExpectedRevision { get; set; }
    }
    public record AppliedDiscountView(Guid? DiscountId, long? DiscountRevision, string Name, string Source, long AmountCents, string? Reason);
    public record DiscountApprovalView(Guid ApprovalId, Guid DraftId, Guid StoreId, Guid RegisterId, int MaxBasisPoints, DateTime ExpiresAt);
    public record DiscountSettingsView(Guid OrganizationId, int CashierManualDiscountLimitBasisPoints, long Revision);
    public class DraftInput : QuoteInput
    {
        public Guid? QuoteId { get; set; }
        [Range(0, 10000000000L)] public long PlannedCashCents { get; set; }
        [Range(0, 10000000000L)] public long PlannedCardCents { get; set; }
    }
    public class RevisionInput { [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; } }
    public class TenderInput
    {
        [Required, RegularExpression("^(cash|card-external)$")] public string Method { get; set; } = "";
        [Range(1, 10000000000L)] public long AmountCents { get; set; }
        // Cash handed over by the customer; only valid for cash and never less than the tender amount.
        [Range(1, 10000000000L)] public long? CashReceivedCents { get; set; }
    }
    public class CompleteDraftInput : RevisionInput
    {
        // Optional for backward compatibility; omitted means no tender is recorded.
        [MaxLength(10)] public TenderInput[]? Tenders { get; set; }
    }
    public record TenderView(string Method, long AmountCents, long? CashReceivedCents, long ChangeCents);
    public record OrganizationView(Guid Id, string Name, string Currency);
    public record StoreImageView(Guid Id, int DisplayOrder, string FileName, string ContentType, long SizeBytes, int Width, int Height, DateTime CreatedAt, string Url);
    public record ImageDownload(byte[] Contents, string ContentType, string FileName);
    public class StoreMapsInput
    {
        [StringLength(2048)] public string? GoogleMapsUrl { get; set; }
        // Explicit coordinates for the store map; both or neither. The server never geocodes addresses.
        [Range(-90, 90)] public decimal? Latitude { get; set; }
        [Range(-180, 180)] public decimal? Longitude { get; set; }
    }
    public record ImageUpload(Stream Contents);
    public record ValidatedStoreImage(byte[] Contents, string ContentType, string Extension, int Width, int Height, string SourceHash);
    public record StoreView(Guid Id, Guid OrganizationId, string Name, string Address, string City, string Region, string PostalCode, string Country, string TimeZoneId, string Hours, string TaxSettingsNotes, string ReceiptSettingsNotes, bool IsActive, bool TaxEnabled = false, int TaxRateBasisPoints = 0, TaxMode TaxMode = TaxMode.Exclusive, long TaxConfigurationRevision = 0, string? GoogleMapsUrl = null, StoreImageView[]? LocationImages = null, decimal? Latitude = null, decimal? Longitude = null);
    public record RegisterView(Guid Id, Guid StoreId, string Name, bool IsActive, DateTime? LastSeenAt = null, bool Online = false, string ReceiptPrinter = "", string Scanner = "", string CardTerminalLabel = "");
    public record AccountView(Guid Id, string Name, string UserName, UserRole Role, bool IsActive, Guid[] StoreIds, Guid[] RegisterIds);
    public record CategoryView(Guid Id, string Name);
    public record ProductView(Guid Id, Guid OrganizationId, Guid? StoreId, string Name, string Sku, string? Barcode, string Category, string Description, string SyncStatus, DateTime CreatedAt, string ReviewStatus = "not-required",
        long? PriceCents = null, string? Currency = null, long Revision = 1, bool IsActive = true, long? StorePriceCents = null, long? CostCents = null);
    public record StoreProductPriceView(Guid StoreId, Guid ProductId, string Currency, long? CatalogPriceCents, long? StorePriceCents, long? EffectivePriceCents, long Revision);
    public record DraftLineView(Guid ProductId, string Name, string Sku, int Quantity, long UnitPriceCents, string PriceSource = "catalog", long? ServerPriceCents = null, string? PriceOverrideReason = null);
    public record QuoteLineView(Guid ProductId, int Quantity, long UnitPriceCents, long? ServerPriceCents, string PriceSource, long LineTotalCents);
    public record DraftView(Guid Id, Guid OrganizationId, Guid StoreId, Guid RegisterId, Guid CashierId, string CashierName, string RegisterName, string Currency, string Status, string PaymentStatus, string CalculationBasis, long Revision, long TotalCents, long PlannedCashCents, long PlannedCardCents, DateTime CreatedAt, DateTime UpdatedAt, DateTime? CompletedAt, DraftLineView[] Lines, long SubtotalCents = 0, long TaxAmountCents = 0, bool TaxEnabled = false, int TaxRateBasisPoints = 0, TaxMode TaxMode = TaxMode.Exclusive, long AppliedTaxConfigurationRevision = 0, long ChangeDueCents = 0, TenderView[]? Tenders = null, Guid? ShiftId = null, long? ReceiptNumber = null, Guid? CustomerId = null, string? CustomerName = null, long DiscountCents = 0, AppliedDiscountView[]? Discounts = null);
    public record QuoteView(Guid QuoteId, Guid DraftId, Guid RegisterId, Guid StoreId, string Currency, long ExpectedRevision, DateTime ExpiresAt,
        long SubtotalCents, long TaxAmountCents, long TotalCents, bool TaxEnabled, int TaxRateBasisPoints, TaxMode TaxMode, long TaxConfigurationRevision, QuoteLineView[]? Lines = null, long DiscountCents = 0, AppliedDiscountView[]? Discounts = null);
    public record ActivityView(string Currency, bool Completed, int Count, long Quantity, long AmountCents);
}
