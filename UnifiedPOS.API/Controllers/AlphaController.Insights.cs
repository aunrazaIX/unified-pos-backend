using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    private const string CsvContentType = "text/csv";

    [EndpointDescription("Store stock directory over every sellable organization product, paginated and searchable. Products without a stock row are status untracked. lowStockOnly returns low and out.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<StockView>>), 200)]
    [HttpGet("stores/{storeId:guid}/stock")] public Task<ResponseMessage> Stock(Guid storeId, [FromQuery] StockQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.StockAsync(storeId, query, page, ct);

    [EndpointDescription("Audited stock adjustment: received, damaged, count or other. Owner/Admin or selected-store Manager. Cannot make on-hand negative.")]
    [ProducesResponseType(typeof(Envelope<StockView>), 200)]
    [HttpPost("stores/{storeId:guid}/stock/adjustments")] public Task<ResponseMessage> AdjustStock(Guid storeId, StockAdjustmentInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.AdjustStockAsync(storeId, model, key, ct);

    [ProducesResponseType(typeof(Envelope<StockView>), 200)]
    [HttpPut("stores/{storeId:guid}/stock/{productId:guid}/reorder-level")] public Task<ResponseMessage> SetReorderLevel(Guid storeId, Guid productId, ReorderLevelInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SetReorderLevelAsync(storeId, productId, model, key, ct);

    [ProducesResponseType(typeof(Envelope<DataListResponse<StockMovementView>>), 200)]
    [HttpGet("stores/{storeId:guid}/stock/movements")] public Task<ResponseMessage> StockMovements(Guid storeId, [FromQuery] StockMovementQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.StockMovementsAsync(storeId, query, page, ct);

    [EndpointDescription("Catalog page counts: total, pending, synced, unpriced, low-stock and out-of-stock products. Optional storeId narrows stock counts.")]
    [ProducesResponseType(typeof(Envelope<CatalogSummaryView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/catalog/summary")] public Task<ResponseMessage> CatalogSummary(Guid organizationId, [FromQuery] Guid? storeId, CancellationToken ct) => service.CatalogSummaryAsync(organizationId, storeId, ct);

    [EndpointDescription("Cashier register heartbeat. No Idempotency-Key; writes at most every 15 seconds. Registers are online within 2 minutes of the last heartbeat.")]
    [ProducesResponseType(typeof(Envelope<HeartbeatView>), 200)]
    [HttpPost("registers/{registerId:guid}/heartbeat")] public Task<ResponseMessage> Heartbeat(Guid registerId, CancellationToken ct) => service.HeartbeatAsync(registerId, ct);

    [EndpointDescription("Descriptive device labels only: receiptPrinter, scanner, cardTerminalLabel. No terminal pairing or payment.")]
    [ProducesResponseType(typeof(Envelope<RegisterView>), 200)]
    [HttpPut("stores/{storeId:guid}/registers/{registerId:guid}/devices")] public Task<ResponseMessage> SaveRegisterDevices(Guid storeId, Guid registerId, RegisterDevicesInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveRegisterDevicesAsync(storeId, registerId, model, key, ct);

    [EndpointDescription("Completed-sale report between from (inclusive) and to (exclusive), at most 366 days, grouped by day|hour (UTC), store, register, cashier or category. Rows and totals are per currency. Each row adds splitTenderCount/Cents (cash plus card-external tenders), untenderedCount/Cents (no recorded tenders) and unitCount (quantities sold, before refunds); store, register and cashier rows add peakHour (0–23, each sale's store zone, ties to the earliest hour) and peakHourNetSalesCents, null elsewhere and on totals. Owner/Admin and Platform organization-wide; Manager pinned to the selected store; Cashier 403.")]
    [ProducesResponseType(typeof(Envelope<SalesReportView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/reports/sales")] public Task<ResponseMessage> SalesReport(Guid organizationId, [FromQuery] ReportQuery query, CancellationToken ct) => service.SalesReportAsync(organizationId, query, ct);

    [Produces(CsvContentType)]
    [HttpGet("organizations/{organizationId:guid}/reports/sales/export")]
    public async Task<IActionResult> ExportSalesReport(Guid organizationId, [FromQuery] ReportQuery query, CancellationToken ct) => Csv(await service.ExportSalesReportAsync(organizationId, query, ct));

    [ProducesResponseType(typeof(Envelope<TopProductsView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/reports/top-products")] public Task<ResponseMessage> TopProducts(Guid organizationId, [FromQuery] ReportQuery query, CancellationToken ct) => service.TopProductsAsync(organizationId, query, ct);

    [Produces(CsvContentType)]
    [HttpGet("organizations/{organizationId:guid}/reports/top-products/export")]
    public async Task<IActionResult> ExportTopProducts(Guid organizationId, [FromQuery] ReportQuery query, CancellationToken ct) => Csv(await service.ExportTopProductsAsync(organizationId, query, ct));

    [EndpointDescription("Today's sales per currency (store time zone), open drafts, open shifts, registers online and low/out-of-stock counts.")]
    [ProducesResponseType(typeof(Envelope<StoreSummaryView>), 200)]
    [HttpGet("stores/{storeId:guid}/summary")] public Task<ResponseMessage> StoreSummary(Guid storeId, CancellationToken ct) => service.StoreSummaryAsync(storeId, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [EndpointDescription("Platform-only read-only cross-organization summary: stores, registers and today's (UTC) completed sales per currency.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<PlatformOrganizationSummary>>), 200)]
    [HttpGet("platform/summary")] public Task<ResponseMessage> PlatformSummary([FromQuery] Pagination page, CancellationToken ct) => service.PlatformSummaryAsync(page, ct);

    private FileContentResult Csv(CsvFile file)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(file.Content, CsvContentType + "; charset=utf-8", file.FileName);
    }
}
