
namespace UnifiedPOS.Domain.Entities
{
    // Each sellable variant has its own SKU, barcode and inventory record.
    public class Product : Entity
    {
        public Guid OrganizationId { get; set; }
        public string? NormalizedName { get; set; }
        public string Description { get; set; } = "";
        public DateTime? SyncedOn { get; set; }
        public Guid CategoryId { get; set; }
        public Category Category { get; set; } = null!;
        public Guid? ParentProductId { get; set; }
        public string Name { get; set; } = "";
        public string Sku { get; set; } = "";
        public string? Barcode { get; set; }
        public decimal Price { get; set; }
        // Authoritative alpha catalog price in Currency minor units; null means not yet priced.
        public long? PriceCents { get; set; }
        // Organization-level unit cost in the price currency; null when unknown.
        public long? CostCents { get; set; }
        public string? Currency { get; set; }
        public long Revision { get; set; } = 1;
        public bool IsTaxable { get; set; } = true;
        public int MinimumAge { get; set; }
        public bool IsActive { get; set; } = true;
        public bool PendingReview { get; set; }
        public Guid? SubmittedAtLocationId { get; set; }
        public Guid? ReviewedBy { get; set; }
        public DateTime? ReviewedOn { get; set; }
        public string? ReviewReason { get; set; }
        public Guid? MergedIntoId { get; set; }
    }
}
