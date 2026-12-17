namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum RaffleFrequency
{
    Monthly,
    Quarterly,
}

public enum RaffleStatus
{
    Open,
    Closed,
    Drawn,
}

public sealed class Raffle
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }

    /// <summary>First day of the period, in <c>program.timezone</c>.</summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>Last day of the period (inclusive), in <c>program.timezone</c>.</summary>
    public DateOnly PeriodEnd { get; set; }

    public RaffleFrequency Frequency { get; set; }
    public RaffleStatus Status { get; set; } = RaffleStatus.Open;
    public long PrizeCents { get; set; }
    public int WinnersCount { get; set; }

    /// <summary>
    /// Expired points per entry (BR-F03), copied from <c>raffle.points_per_entry</c> when the period opens, like the
    /// prize and winner count, so a settings change applies to future periods only.
    /// </summary>
    public int PointsPerEntry { get; set; }

    /// <summary>Hex of the random seed used for the draw, so it can be reproduced (BR-F05).</summary>
    public string? Seed { get; set; }

    public DateTimeOffset? DrawnAt { get; set; }
    public Guid? DrawnBy { get; set; }
}
