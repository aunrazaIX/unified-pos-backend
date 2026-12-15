using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("Find a completed sale by receipt number within an authorized store and return refundable quantities and revision.")]
    [ProducesResponseType(typeof(Envelope<SaleRefundsView>), 200)]
    [HttpGet("stores/{storeId:guid}/receipts/{receiptNumber:long}/refundable")]
    public Task<ResponseMessage> RefundableReceipt(Guid storeId, long receiptNumber, CancellationToken ct) => service.RefundableReceiptAsync(storeId, receiptNumber, ct);

    [EndpointDescription("Cashier directly refunds selected lines from a completed receipt in their assigned store. No payment gateway or stock update is performed.")]
    [ProducesResponseType(typeof(Envelope<RefundView>), 200)]
    [HttpPost("stores/{storeId:guid}/receipts/{receiptNumber:long}/refunds")]
    public Task<ResponseMessage> RefundReceiptSale(Guid storeId, long receiptNumber, RefundInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.RefundReceiptSaleAsync(storeId, receiptNumber, model, key, ct);

    [EndpointDescription("Refund state of a completed sale: refundable quantities per line, refunded total and the refund revision to send as expectedRevision. Same read scope as the sale.")]
    [ProducesResponseType(typeof(Envelope<SaleRefundsView>), 200)]
    [HttpGet("sales/{id:guid}/refunds")] public Task<ResponseMessage> SaleRefunds(Guid id, CancellationToken ct) => service.SaleRefundsAsync(id, ct);

    [EndpointDescription("Partial or full line refund of a completed sale. Owner/Admin or selected-store Manager; PlatformAdmin and Cashier 403. Does not update stock or require a cash drawer. The sale itself stays immutable.")]
    [ProducesResponseType(typeof(Envelope<RefundView>), 200)]
    [HttpPost("sales/{id:guid}/refunds")] public Task<ResponseMessage> RefundSale(Guid id, RefundInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.RefundSaleAsync(id, model, key, ct);

    [EndpointDescription("Void (full reversal) of a completed sale with no prior refunds. Same roles as refunds; no cash drawer is required.")]
    [ProducesResponseType(typeof(Envelope<RefundView>), 200)]
    [HttpPost("sales/{id:guid}/void")] public Task<ResponseMessage> VoidSale(Guid id, VoidInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.VoidSaleAsync(id, model, key, ct);

    [EndpointDescription("Structured refund or void receipt. Same read scope as the original sale. Not a fiscal document.")]
    [ProducesResponseType(typeof(Envelope<RefundReceiptView>), 200)]
    [HttpGet("refunds/{id:guid}/receipt")] public Task<ResponseMessage> RefundReceipt(Guid id, CancellationToken ct) => service.RefundReceiptAsync(id, ct);
}
