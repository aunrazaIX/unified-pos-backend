namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum PrizePayout
{
    Points,
    Voucher,
}

public sealed class RaffleWinner
{
    public Guid Id { get; set; }
    public Guid RaffleId { get; set; }
    public Guid CustomerId { get; set; }
    public int Entries { get; set; }
    public long PrizeCents { get; set; }
    public PrizePayout Payout { get; set; }

    /// <summary>The prize lot when <see cref="Payout"/> is points.</summary>
    public Guid? LotId { get; set; }

    /// <summary>The code the store honors when <see cref="Payout"/> is voucher.</summary>
    public string? VoucherCode { get; set; }
}
