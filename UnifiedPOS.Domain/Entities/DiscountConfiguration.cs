namespace UnifiedPOS.Domain.Entities;

public sealed class DiscountConfiguration : Entity
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string Currency { get; set; } = "";
    public string Type { get; set; } = "";
    public string State { get; set; } = "draft";
    public long Revision { get; set; } = 1;
    public string? Coupon { get; set; }
    public string ConfigurationJson { get; set; } = "";
}
