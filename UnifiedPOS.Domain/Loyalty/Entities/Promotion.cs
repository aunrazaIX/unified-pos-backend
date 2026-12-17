namespace UnifiedPOS.Domain.Loyalty.Entities;

/// <summary>Mirror of a Modisoft promotion, for display and push (BR-M01).</summary>
public sealed class Promotion
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public string? ImageUrl { get; set; }
    public string? ModisoftPromoRef { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }

    /// <summary>Higher wins when a store has several active promotions (BR-M03).</summary>
    public int Priority { get; set; }

    public bool Active { get; set; } = true;

    public List<PromotionStore> Stores { get; set; } = [];
}

public sealed class PromotionStore
{
    public Guid PromotionId { get; set; }
    public Guid StoreId { get; set; }
}
