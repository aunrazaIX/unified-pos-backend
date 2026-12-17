namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum OtpPurpose
{
    Register,
    Login,
}

public sealed class OtpChallenge
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public required string PhoneE164 { get; set; }
    public OtpPurpose Purpose { get; set; }
    public required string CodeHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int Attempts { get; set; }

    /// <summary>JSON: the pending registration (email, names) until the code is verified.</summary>
    public string? Payload { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }
}
