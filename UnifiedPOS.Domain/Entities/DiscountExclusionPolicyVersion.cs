namespace UnifiedPOS.Domain.Entities;

public sealed class DiscountExclusionPolicyVersion : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid PolicyId { get; set; }
    public long Revision { get; set; }
    public string ProductIdsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
}
