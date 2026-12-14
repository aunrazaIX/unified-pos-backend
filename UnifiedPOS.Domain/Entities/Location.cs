
namespace UnifiedPOS.Domain.Entities
{
    public class Location : Entity
    {
        public string? GoogleMapsUrl { get; set; }
        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }
        public List<StoreLocationImage> LocationImages { get; set; } = [];
        public Guid OrganizationId { get; set; }
        public string City { get; set; } = "";
        public string Region { get; set; } = "";
        public string PostalCode { get; set; } = "";
        public string Country { get; set; } = "";
        public string TaxSettingsNotes { get; set; } = "";
        public string ReceiptSettingsNotes { get; set; } = "";
        public string Name { get; set; } = "";
        public string Address { get; set; } = "";
        public string TimeZoneId { get; set; } = "UTC";
        public string ReceiptHeader { get; set; } = "";
        public string ReceiptFooter { get; set; } = "";
        public bool ShowTaxBreakdown { get; set; } = true;
        public long ReceiptSettingsRevision { get; set; }
        public string Hours { get; set; } = "";
        public bool TaxEnabled { get; set; }
        public int TaxRateBasisPoints { get; set; }
        public UnifiedPOS.Domain.Enums.TaxMode TaxMode { get; set; }
        public long TaxConfigurationRevision { get; set; }
        public decimal TaxRate { get; set; }
        public bool IsActive { get; set; }
    }
}
