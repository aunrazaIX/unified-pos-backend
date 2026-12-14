namespace UnifiedPOS.Domain.Entities;

// Immutable stock ledger entry. Sales reference the completed draft; manual adjustments carry a reason and note.
public class StockMovement : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    public decimal QuantityDelta { get; set; }
    public decimal ResultingOnHand { get; set; }
    public string Reason { get; set; } = "";
    public string Note { get; set; } = "";
    public Guid ActorId { get; set; }
    public Guid? DraftId { get; set; }
}
