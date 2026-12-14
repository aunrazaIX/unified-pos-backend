using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("Cashier manual-discount limit in basis points of the sale; above it a manager approval is required. Owner/Admin; PlatformAdmin read-only.")]
    [ProducesResponseType(typeof(Envelope<DiscountSettingsView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/discount-settings")] public Task<ResponseMessage> DiscountSettings(Guid organizationId, CancellationToken ct) => service.DiscountSettingsAsync(organizationId, ct);

    [ProducesResponseType(typeof(Envelope<DiscountSettingsView>), 200)]
    [HttpPut("organizations/{organizationId:guid}/discount-settings")] public Task<ResponseMessage> SaveDiscountSettings(Guid organizationId, DiscountSettingsInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveDiscountSettingsAsync(organizationId, model, key, ct);

    [EndpointDescription("Manager approval for one draft's manual discount up to maxBasisPoints. Valid 15 minutes and consumed when the sale completes. Owner/Admin or selected-store Manager.")]
    [ProducesResponseType(typeof(Envelope<DiscountApprovalView>), 200)]
    [HttpPost("drafts/{draftId:guid}/discount-approvals")] public Task<ResponseMessage> ApproveDiscount(Guid draftId, DiscountApprovalInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.ApproveDiscountAsync(draftId, model, key, ct);
}
