namespace UnifiedPOS.Domain.Entities;

public sealed class DiscountConfigurationVersion : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid DiscountId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "";
    public string ConfigurationJson { get; set; } = "";
    public Guid ActorId { get; set; }
}
