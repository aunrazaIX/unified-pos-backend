namespace UnifiedPOS.Domain.Loyalty.Entities;

/// <summary>Expired points from one lot credited to a raffle period (BR-F02). Unique per lot.</summary>
public sealed class RaffleContribution
{
    public Guid Id { get; set; }
    public Guid RaffleId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid LotId { get; set; }
    public int ExpiredPoints { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
