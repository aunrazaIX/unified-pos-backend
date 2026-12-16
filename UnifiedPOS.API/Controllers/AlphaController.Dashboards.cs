using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Platform activity across all organizations, or one organization/store. UTC today|week|month|year; all amounts are minor units and grouped by currency. Categories carry previousAmountCents and changeBasisPoints (null when the previous amount is 0). Finance and loyalty metrics are null.")]
    [ProducesResponseType(typeof(Envelope<ActivityDashboardView>), 200)]
    [HttpGet("platform/activity")]
    public Task<ResponseMessage> Activity([FromQuery] ActivityQuery query, CancellationToken ct) => service.ActivityDashboardAsync(query, ct);

    [EndpointDescription("Discount usage per discount and currency for completed sales in [from, to), at most 366 days, plus per-currency totals and the number of manual-discount approvals granted. Owner/Admin and Platform organization-wide; Manager pinned to the selected store; Cashier 403.")]
    [ProducesResponseType(typeof(Envelope<DiscountReportView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/reports/discounts")] public Task<ResponseMessage> DiscountReport(Guid organizationId, [FromQuery] DashboardQuery query, CancellationToken ct) => service.DiscountReportAsync(organizationId, query, ct);

    [EndpointDescription("Identified versus anonymous sales, new versus returning customers (first purchase inside the range) and the top 10 customers per currency by amount. Only id and name are returned, never contact details. Same roles as other reports.")]
    [ProducesResponseType(typeof(Envelope<CustomerReportView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/reports/customers")] public Task<ResponseMessage> CustomerReport(Guid organizationId, [FromQuery] DashboardQuery query, CancellationToken ct) => service.CustomerReportAsync(organizationId, query, ct);

    [EndpointDescription("One-currency dashboard for today|week|month|year in the store zone (UTC organization-wide): net sales, transactions and average basket against the previous period, a series, 24 local hourly totals, top 5 categories plus Other (each with previousAmountCents and changeBasisPoints, null when the previous amount is 0) and a store ranking. The previous period is the same length immediately before; today compares with the same weekday a week earlier.")]
    [ProducesResponseType(typeof(Envelope<OverviewView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/reports/overview")] public Task<ResponseMessage> Overview(Guid organizationId, [FromQuery] OverviewQuery query, CancellationToken ct) => service.OverviewAsync(organizationId, query, ct);

    [EndpointDescription("Progress against a month or year revenue target: net sales so far, linear run-rate projection, elapsed share and attainment in basis points. targetCents is null when no target is set.")]
    [ProducesResponseType(typeof(Envelope<TargetProgressView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/reports/target")] public Task<ResponseMessage> TargetProgress(Guid organizationId, [FromQuery] TargetQuery query, CancellationToken ct) => service.TargetProgressAsync(organizationId, query, ct);

    [EndpointDescription("Revenue targets (at most 500). Owner/Admin and Platform read all; Manager sees the selected store's targets; Cashier 403.")]
    [ProducesResponseType(typeof(Envelope<TargetView[]>), 200)]
    [HttpGet("organizations/{organizationId:guid}/targets")] public Task<ResponseMessage> Targets(Guid organizationId, [FromQuery] TargetQuery query, CancellationToken ct) => service.TargetsAsync(organizationId, query, ct);

    [EndpointDescription("Create (expectedRevision 0) or update a target for one period, store (or organization-wide) and currency. Owner/Admin only; audited as Alpha.Target.Saved.")]
    [ProducesResponseType(typeof(Envelope<TargetView>), 200)]
    [HttpPut("organizations/{organizationId:guid}/targets")] public Task<ResponseMessage> SaveTarget(Guid organizationId, TargetInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveTargetAsync(organizationId, model, key, ct);

    [EndpointDescription("Open operational exceptions derived from existing records, newest first: pending discount approvals, refunds and voids, manual stock adjustments and cash variances from the last `days` (default 7), and shifts open longer than 24 hours (kind day-close). Read-only.")]
    [ProducesResponseType(typeof(Envelope<ExceptionItem[]>), 200)]
    [HttpGet("organizations/{organizationId:guid}/exceptions")] public Task<ResponseMessage> Exceptions(Guid organizationId, [FromQuery] ExceptionQuery query, CancellationToken ct) => service.ExceptionsAsync(organizationId, query, ct);

    [EndpointDescription("Store health: registers with online flag (heartbeat within 2 minutes), last seen and device labels, last sale time, open shifts and integration status (Thrive catalog sync reports not-integrated). Cashier 403; Manager only for the selected store.")]
    [ProducesResponseType(typeof(Envelope<StoreHealthView>), 200)]
    [HttpGet("stores/{id:guid}/health")] public Task<ResponseMessage> StoreHealth(Guid id, CancellationToken ct) => service.StoreHealthAsync(id, ct);

    [EndpointDescription("Active manual-method discounts the register's store can apply now in the organization currency, with a value summary. Assigned Cashier, selected-store Manager, Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<ManualDiscountOption[]>), 200)]
    [HttpGet("registers/{id:guid}/discounts/manual")] public Task<ResponseMessage> ManualDiscounts(Guid id, CancellationToken ct) => service.ManualDiscountsAsync(id, ct);
}
