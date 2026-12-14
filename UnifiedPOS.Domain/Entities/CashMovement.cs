namespace UnifiedPOS.Domain.Entities;

// Immutable pay-in, pay-out or safe drop recorded against an open cash shift.
public class CashMovement : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid ShiftId { get; set; }
    public string Type { get; set; } = "";
    public long AmountCents { get; set; }
    public string Reason { get; set; } = "";
    public Guid ActorId { get; set; }
    public string ActorName { get; set; } = "";
}
