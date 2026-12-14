using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("Open the register's cash drawer. Cashier assigned to the register only. One open shift per register; currency is the organization currency.")]
    [ProducesResponseType(typeof(Envelope<ShiftView>), 200)]
    [HttpPost("registers/{registerId:guid}/shifts")] public Task<ResponseMessage> OpenShift(Guid registerId, OpenShiftInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.OpenShiftAsync(registerId, model, key, ct);

    [EndpointDescription("The register's open shift with live expected cash, or data null when none is open.")]
    [ProducesResponseType(typeof(Envelope<ShiftView>), 200)]
    [HttpGet("registers/{registerId:guid}/shifts/current")] public Task<ResponseMessage> CurrentShift(Guid registerId, CancellationToken ct) => service.CurrentShiftAsync(registerId, ct);

    [EndpointDescription("Store shift history, newest first. Optional status=open|closed and registerId. Cashiers see only their assigned registers.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<ShiftView>>), 200)]
    [HttpGet("stores/{storeId:guid}/shifts")] public Task<ResponseMessage> StoreShifts(Guid storeId, [FromQuery] ShiftQuery query, [FromQuery] Pagination page, CancellationToken ct) => service.StoreShiftsAsync(storeId, query, page, ct);

    [ProducesResponseType(typeof(Envelope<ShiftView>), 200)]
    [HttpGet("shifts/{id:guid}")] public Task<ResponseMessage> Shift(Guid id, CancellationToken ct) => service.ShiftAsync(id, ct);

    [ProducesResponseType(typeof(Envelope<DataListResponse<CashMovementView>>), 200)]
    [HttpGet("shifts/{id:guid}/cash-movements")] public Task<ResponseMessage> CashMovements(Guid id, [FromQuery] Pagination page, CancellationToken ct) => service.CashMovementsAsync(id, page, ct);

    [EndpointDescription("Record pay-in, pay-out or drop with expectedRevision of the shift. Assigned cashier or selected-store Manager. Pay-outs and drops cannot exceed expected cash.")]
    [ProducesResponseType(typeof(Envelope<ShiftView>), 200)]
    [HttpPost("shifts/{id:guid}/cash-movements")] public Task<ResponseMessage> AddCashMovement(Guid id, CashMovementInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.AddCashMovementAsync(id, model, key, ct);

    [EndpointDescription("Close the shift: server snapshots expected cash, counted cash and variance. Assigned cashier, selected-store Manager or Owner/Admin. Closed shifts are immutable.")]
    [ProducesResponseType(typeof(Envelope<ShiftView>), 200)]
    [HttpPost("shifts/{id:guid}/close")] public Task<ResponseMessage> CloseShift(Guid id, CloseShiftInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CloseShiftAsync(id, model, key, ct);

    [EndpointDescription("Z report for one store business day in the store time zone. Owner/Admin or selected-store Manager. Requires every shift closed; one close per day; totals per currency; immutable.")]
    [ProducesResponseType(typeof(Envelope<DayCloseView>), 200)]
    [HttpPost("stores/{storeId:guid}/day-closes")] public Task<ResponseMessage> CreateDayClose(Guid storeId, DayCloseInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CreateDayCloseAsync(storeId, model, key, ct);

    [ProducesResponseType(typeof(Envelope<DataListResponse<DayCloseView>>), 200)]
    [HttpGet("stores/{storeId:guid}/day-closes")] public Task<ResponseMessage> DayCloses(Guid storeId, [FromQuery] Pagination page, CancellationToken ct) => service.DayClosesAsync(storeId, page, ct);

    [ProducesResponseType(typeof(Envelope<ReceiptSettingsView>), 200)]
    [HttpGet("stores/{storeId:guid}/receipt-settings")] public Task<ResponseMessage> ReceiptSettings(Guid storeId, CancellationToken ct) => service.ReceiptSettingsAsync(storeId, ct);

    [EndpointDescription("Structured receipt header, footer and tax breakdown toggle with expectedRevision (0 initially). Platform, Owner/Admin or selected-store Manager.")]
    [ProducesResponseType(typeof(Envelope<ReceiptSettingsView>), 200)]
    [HttpPut("stores/{storeId:guid}/receipt-settings")] public Task<ResponseMessage> SaveReceiptSettings(Guid storeId, ReceiptSettingsInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveReceiptSettingsAsync(storeId, model, key, ct);

    [EndpointDescription("Structured receipt for a completed sale. Never claims fiscal or gateway status. Same read scope as the sale.")]
    [ProducesResponseType(typeof(Envelope<ReceiptView>), 200)]
    [HttpGet("sales/{id:guid}/receipt")] public Task<ResponseMessage> Receipt(Guid id, CancellationToken ct) => service.ReceiptAsync(id, ct);
}
