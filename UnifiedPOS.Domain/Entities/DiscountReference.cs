namespace UnifiedPOS.Domain.Entities;

public sealed class DiscountReference : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid? DiscountId { get; set; }
    public Guid? PolicyId { get; set; }
    public string Kind { get; set; } = "";
    public Guid? ProductId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? StoreId { get; set; }
}
