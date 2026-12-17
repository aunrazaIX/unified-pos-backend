namespace UnifiedPOS.Domain.Loyalty.Entities;

public enum CustomerStatus
{
    Active,
    Suspended,
}

/// <summary>
/// Loyalty profile of a POS customer. The POS <c>Customer</c> row is the account; this row exists once that customer
/// has signed up in the loyalty app, so <see cref="CustomerId"/> is both its key and the id every points row uses.
/// </summary>
public sealed class LoyaltyMember
{
    public Guid CustomerId { get; set; }
    public Guid OrganizationId { get; set; }

    /// <summary>Public id shown under the QR code (BR-R04); unique within the organization.</summary>
    public required string MemberCode { get; set; }

    public required string PhoneE164 { get; set; }

    /// <summary>Stored lowercased; unique case-insensitively within the organization (BR-R02).</summary>
    public required string Email { get; set; }

    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTimeOffset PhoneVerifiedAt { get; set; }
    public bool PushOptIn { get; set; }
    public bool LocationOptIn { get; set; }
    public string? PushToken { get; set; }
    public CustomerStatus Status { get; set; } = CustomerStatus.Active;
    public DateTimeOffset CreatedAt { get; set; }
}
