using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Globally paginated completed sales across authorized organizations. Optional organization, store, register, cashier, UTC range, currency and search filters.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<DraftView>>), 200)]
    [HttpGet("platform/completed-sales")]
    public Task<ResponseMessage> PlatformCompletedSales([FromQuery] PlatformDirectoryQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformDraftsAsync(query, true, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Globally paginated drafts across authorized organizations. Optional organization, store, register, cashier, UTC range, currency and search filters.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<DraftView>>), 200)]
    [HttpGet("platform/drafts")]
    public Task<ResponseMessage> PlatformDrafts([FromQuery] PlatformDirectoryQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformDraftsAsync(query, false, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Completed sales grouped across organizations and stores, with global pagination and per-currency totals. UTC from inclusive, to exclusive, at most 366 days. Rows and totals carry split-tender, untendered and unit counts; store, register and cashier rows carry peakHour and peakHourNetSalesCents in each sale's store zone (null on totals).")]
    [ProducesResponseType(typeof(Envelope<PlatformSalesReportView>), 200)]
    [HttpGet("platform/reports/sales")]
    public Task<ResponseMessage> PlatformSalesReport([FromQuery] PlatformReportQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformSalesReportAsync(query, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [Produces("text/csv")]
    [HttpGet("platform/reports/sales/export")]
    public async Task<IActionResult> ExportPlatformSalesReport([FromQuery] PlatformReportQuery query, CancellationToken ct) => Csv(await service.ExportPlatformSalesReportAsync(query, ct));

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Globally paginated top products across organizations and stores, with per-currency amounts and UTC range.")]
    [ProducesResponseType(typeof(Envelope<PlatformTopProductsView>), 200)]
    [HttpGet("platform/reports/top-products")]
    public Task<ResponseMessage> PlatformTopProducts([FromQuery] PlatformReportQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformTopProductsAsync(query, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [Produces("text/csv")]
    [HttpGet("platform/reports/top-products/export")]
    public async Task<IActionResult> ExportPlatformTopProducts([FromQuery] PlatformReportQuery query, CancellationToken ct) => Csv(await service.ExportPlatformTopProductsAsync(query, ct));

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Discount usage across organizations and stores, globally paginated with per-currency totals.")]
    [ProducesResponseType(typeof(Envelope<PlatformDiscountReportView>), 200)]
    [HttpGet("platform/reports/discounts")]
    public Task<ResponseMessage> PlatformDiscounts([FromQuery] PlatformReportQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformDiscountReportAsync(query, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Identified and anonymous sales plus globally paginated top customers, scoped across organizations and stores.")]
    [ProducesResponseType(typeof(Envelope<PlatformCustomerReportView>), 200)]
    [HttpGet("platform/reports/customers")]
    public Task<ResponseMessage> PlatformCustomers([FromQuery] PlatformReportQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformCustomerReportAsync(query, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Globally paginated revenue targets across organizations and stores; read-only.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<TargetView>>), 200)]
    [HttpGet("platform/targets")]
    public Task<ResponseMessage> PlatformTargets([FromQuery] PlatformTargetQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformTargetsAsync(query, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Progress for configured month or year targets, globally paginated. period and periodStart are required. Each target uses its store time zone; organization targets use UTC.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<PlatformTargetProgressView>>), 200)]
    [HttpGet("platform/reports/target-progress")]
    public Task<ResponseMessage> PlatformTargetProgress([FromQuery] PlatformTargetQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformTargetProgressAsync(query, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Operational exceptions across organizations, globally paginated, newest first.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<PlatformExceptionItem>>), 200)]
    [HttpGet("platform/exceptions")]
    public Task<ResponseMessage> PlatformExceptions([FromQuery] PlatformExceptionQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformExceptionsAsync(query, page, ct);
}
