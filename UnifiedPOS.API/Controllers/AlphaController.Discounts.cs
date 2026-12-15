using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [Authorize(Roles = "PlatformAdmin,Owner,Admin,Manager")]
    [HttpGet("organizations/{organizationId:guid}/discounts")]
    [EndpointDescription("Configuration directory (summary fields only). PlatformAdmin any organization; Owner/Admin own organization and the selected-store Manager read-only; Cashier 403. Standard pagination and case-insensitive name search; includes archived configurations. executable is true only for active discounts.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<DiscountSummary>>), 200)]
    public Task<ResponseMessage> Discounts(Guid organizationId, [FromQuery] Pagination page, CancellationToken ct) => service.DiscountsAsync(organizationId, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("organizations/{organizationId:guid}/discounts/{id:guid}")]
    [ProducesResponseType(typeof(Envelope<DiscountView>), 200)]
    public Task<ResponseMessage> Discount(Guid organizationId, Guid id, CancellationToken ct) => service.DiscountAsync(organizationId, id, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [RequestSizeLimit(256 * 1024)]
    [HttpPost("organizations/{organizationId:guid}/discounts")]
    [EndpointDescription("Create Draft configuration only. Benefit.type selects one of 20 typed schemas. Monetary integers are organization currency minor units; percentages are integer basis points. Omitted optional sections use unrestricted defaults. No discount is applied. Requires UUID Idempotency-Key.")]
    [ProducesResponseType(typeof(Envelope<DiscountView>), 200)]
    public Task<ResponseMessage> CreateDiscount(Guid organizationId, ConfigurationInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveDiscountAsync(organizationId, null, model, 0, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [RequestSizeLimit(256 * 1024)]
    [HttpPut("organizations/{organizationId:guid}/discounts/{id:guid}")]
    [EndpointDescription("Replace the complete configuration with expectedRevision. Omitted optional sections clear previous restrictions. Saving returns lifecycle to Draft. Archived configurations cannot change. Does not update organization-wide exclusions.")]
    [ProducesResponseType(typeof(Envelope<DiscountView>), 200)]
    public Task<ResponseMessage> UpdateDiscount(Guid organizationId, Guid id, UpdateInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveDiscountAsync(organizationId, id, model.Configuration, model.ExpectedRevision, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpPost("organizations/{organizationId:guid}/discounts/{id:guid}/lifecycle")]
    [EndpointDescription("Explicit revision-controlled draft/configured/paused/archived lifecycle. Configured means configuration marked complete, never live/executable. Archive is terminal and preserves history/references. No hard-delete endpoint exists.")]
    [ProducesResponseType(typeof(Envelope<DiscountView>), 200)]
    public Task<ResponseMessage> DiscountLifecycle(Guid organizationId, Guid id, LifecycleInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DiscountLifecycleAsync(organizationId, id, model, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("organizations/{organizationId:guid}/discounts/{id:guid}/versions")]
    [EndpointDescription("Immutable configuration and lifecycle snapshots, newest revision first. Standard page bounds; searchString is not supported on history.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<VersionView>>), 200)]
    public Task<ResponseMessage> DiscountVersions(Guid organizationId, Guid id, [FromQuery] Pagination page, CancellationToken ct) => service.DiscountHistoryAsync(organizationId, id, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("organizations/{organizationId:guid}/discount-product-exclusions")]
    [ProducesResponseType(typeof(Envelope<PolicyView>), 200)]
    public Task<ResponseMessage> DiscountExclusions(Guid organizationId, CancellationToken ct) => service.DiscountPolicyAsync(organizationId, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [RequestSizeLimit(256 * 1024)]
    [HttpPut("organizations/{organizationId:guid}/discount-product-exclusions")]
    [EndpointDescription("Independently replace global product exclusions using expectedRevision (0 for absent policy). Up to 500 distinct product IDs in the target organization. Empty array explicitly clears. Future cart allocation must honor exclusions; nothing is applied in this phase.")]
    [ProducesResponseType(typeof(Envelope<PolicyView>), 200)]
    public Task<ResponseMessage> SaveDiscountExclusions(Guid organizationId, PolicyInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveDiscountPolicyAsync(organizationId, model, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("organizations/{organizationId:guid}/discount-product-exclusions/versions")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<PolicyVersionView>>), 200)]
    public Task<ResponseMessage> DiscountExclusionVersions(Guid organizationId, [FromQuery] Pagination page, CancellationToken ct) => service.DiscountPolicyHistoryAsync(organizationId, page, ct);
}
