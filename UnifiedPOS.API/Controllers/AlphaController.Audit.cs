using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("Organization audit events, newest first. Owner/Admin: whole organization; Manager: selected store only; PlatformAdmin: read-only; Cashier: 403. Filters: from/to (UTC, half-open), storeId, actorId, entityId, action prefix. Events carry identifiers and short reasons only—never credentials or operation payloads.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<AuditEventView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/audit-events")] public Task<ResponseMessage> AuditEvents(Guid organizationId, [FromQuery] AuditEventQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.AuditEventsAsync(organizationId, query, page, ct);
}
