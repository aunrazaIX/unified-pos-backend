namespace UnifiedPOS.Domain.Loyalty.Entities;

/// <summary>Loyalty-only attributes of a POS store (<c>Location</c>); name, address and coordinates stay on the location.</summary>
public sealed class LoyaltyStoreProfile
{
    public Guid LocationId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Code { get; set; }

    /// <summary>Null means <c>geofence.default_radius_m</c>.</summary>
    public int? GeofenceRadiusM { get; set; }

    public bool IsPilot { get; set; }
}
