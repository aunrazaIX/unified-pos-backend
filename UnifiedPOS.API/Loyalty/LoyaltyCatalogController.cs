using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.API.Loyalty.Contracts;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.API.Loyalty;

/// <summary>Stores and current offers of an organization's program. Public: the app can show them before sign-in.</summary>
[LoyaltyApi, ApiController, Produces("application/json")]
[AllowAnonymous]
[Route(LoyaltyApiAttribute.RoutePrefix)]
public sealed class LoyaltyCatalogController(ILoyaltyCatalogService catalog) : ControllerBase
{
    /// <summary>Active stores set up for loyalty, with their geofence radius.</summary>
    [HttpGet("stores")]
    public async Task<IReadOnlyList<StoreResponse>> Stores([FromQuery(Name = "organization_id")] Guid organizationId, CancellationToken ct)
    {
        RequireOrganization(organizationId);
        return (await catalog.ListStoresAsync(organizationId, ct)).Select(s => s.ToResponse()).ToList();
    }

    /// <summary>Promotions running now, highest priority first (BR-M03), optionally at one store.</summary>
    [HttpGet("promotions")]
    public async Task<IReadOnlyList<PromotionResponse>> Promotions(
        [FromQuery(Name = "organization_id")] Guid organizationId, [FromQuery(Name = "store_id")] Guid? storeId, CancellationToken ct)
    {
        RequireOrganization(organizationId);
        return (await catalog.ListActivePromotionsAsync(organizationId, storeId, ct)).Select(p => p.ToResponse()).ToList();
    }

    private static void RequireOrganization(Guid organizationId)
    {
        if (organizationId == Guid.Empty)
        {
            throw new DomainError(ErrorCodes.ValidationError, "organization_id is required.");
        }
    }
}
