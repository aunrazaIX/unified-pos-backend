namespace UnifiedPOS.Domain.Entities;

// Contiguous heartbeat coverage for a register; a gap longer than the online window starts a new interval.
public class RegisterOnlineInterval : Entity
{
    public Guid RegisterId { get; set; }
    public Guid StoreId { get; set; }
    public DateTime StartedOn { get; set; }
    public DateTime LastSeenOn { get; set; }
}
