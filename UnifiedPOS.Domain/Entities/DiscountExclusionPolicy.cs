namespace UnifiedPOS.Domain.Entities;

public sealed class DiscountExclusionPolicy : Entity
{
    public Guid OrganizationId { get; set; }
    public long Revision { get; set; } = 1;
    public string ProductIdsJson { get; set; } = "[]";
}
