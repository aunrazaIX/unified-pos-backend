namespace UnifiedPOS.Domain.Loyalty;

public enum ActorType
{
    System,
    Staff,
    Customer,
}

/// <summary>Who caused a change: written to <c>audit_log</c> and to <c>created_by</c>/<c>decided_by</c> columns.</summary>
public sealed record Actor(ActorType Type, Guid? Id)
{
    public static Actor System { get; } = new(ActorType.System, null);

    public static Actor Staff(Guid staffUserId) => new(ActorType.Staff, staffUserId);

    public static Actor Customer(Guid customerId) => new(ActorType.Customer, customerId);

    /// <summary>The id to store in <c>created_by</c>-style columns, which reference staff users only.</summary>
    public Guid? StaffId => Type == ActorType.Staff ? Id : null;
}
