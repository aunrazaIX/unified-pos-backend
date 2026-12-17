using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.API.Loyalty.Contracts;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.API.Loyalty;

/// <summary>
/// Program administration for staff. Platform admins read any organization by sending <c>X-Organization-Id</c>; they
/// cannot change anything. Managers see customers and reports and log refunds for their own store; settings,
/// store profiles, adjustments, refund decisions and the ledger check are for owners and admins.
/// </summary>
[LoyaltyApi, ApiController, Produces("application/json")]
[Authorize(Roles = StaffRoles)]
[Route(LoyaltyApiAttribute.RoutePrefix + "/admin")]
public sealed class LoyaltyAdminController(
    ILoyaltyProgramAdminService program,
    ILoyaltyCustomerAdminService customers,
    ILoyaltyRefundService refunds) : ControllerBase
{
    public const string StaffRoles = "Owner,Admin,Manager,PlatformAdmin";
    public const string AdminRoles = "Owner,Admin";
    public const string AdminReadRoles = "Owner,Admin,PlatformAdmin";
    public const int DefaultPageSize = 50;

    /// <summary>Every setting with its value, default and decision status (CONFIRMED, ASSUMED, OPEN).</summary>
    [HttpGet("settings"), Authorize(Roles = AdminReadRoles)]
    public async Task<SettingsResponse> GetSettings(CancellationToken ct) =>
        new((await program.ListSettingsAsync(ct)).Select(s => s.ToResponse()).ToList());

    /// <summary>Changes settings for future activity only. Validated as a whole (SETTING_INVALID) and audit-logged.</summary>
    [HttpPut("settings"), Authorize(Roles = AdminRoles)]
    public async Task<SettingsResponse> UpdateSettings(UpdateSettingsRequest request, CancellationToken ct) =>
        new((await program.UpdateSettingsAsync(request.Values.ToDictionary(v => v.Key, v => v.Value.GetRawText()), ct))
            .Select(s => s.ToResponse()).ToList());

    /// <summary>The organization's POS stores with their loyalty profile.</summary>
    [HttpGet("stores"), Authorize(Roles = AdminReadRoles)]
    public async Task<IReadOnlyList<StoreResponse>> ListStores(CancellationToken ct) =>
        (await program.ListStoresAsync(ct)).Select(s => s.ToResponse()).ToList();

    [HttpGet("stores/{id:guid}"), Authorize(Roles = AdminReadRoles)]
    public async Task<StoreResponse> GetStore(Guid id, CancellationToken ct) =>
        (await program.GetStoreAsync(id, ct)).ToResponse();

    /// <summary>Sets the store's loyalty code, geofence radius and pilot flag. Name, address and active are edited on the POS location.</summary>
    [HttpPut("stores/{id:guid}"), Authorize(Roles = AdminRoles)]
    public async Task<StoreResponse> UpdateStore(Guid id, UpdateStoreRequest request, CancellationToken ct) =>
        (await program.UpdateStoreProfileAsync(id, new StoreProfileInput(request.Code, request.GeofenceRadiusM, request.IsPilot), ct)).ToResponse();

    /// <summary>Customers matching member code, phone, email or name. Phone and email are masked.</summary>
    [HttpGet("customers")]
    public async Task<AdminCustomerPageResponse> ListCustomers(
        [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery(Name = "page_size")] int pageSize = DefaultPageSize,
        CancellationToken ct = default)
    {
        var result = await customers.SearchAsync(q, page, pageSize, ct);
        return new(result.Items.Select(r => r.ToResponse()).ToList(), result.PageNumber, result.PageSize, result.HasMore);
    }

    /// <summary>One customer with wallet, points by earn date, and the latest ledger entries.</summary>
    [HttpGet("customers/{id:guid}")]
    public async Task<AdminCustomerDetailResponse> GetCustomer(Guid id, CancellationToken ct) =>
        (await customers.GetDetailAsync(id, ct)).ToResponse();

    /// <summary>Adds or removes points with a reason (BR-A01).</summary>
    [HttpPost("customers/{id:guid}/adjustments"), Authorize(Roles = AdminRoles)]
    public async Task<AdjustmentResponse> Adjust(Guid id, AdjustmentRequest request, CancellationToken ct)
    {
        var result = await customers.AdjustAsync(id, request.Points, request.Reason, ct);
        return new AdjustmentResponse(result.Points, result.BalanceBefore, result.BalanceAfter);
    }

    /// <summary>Refund exceptions, newest first. Managers see their own store's.</summary>
    [HttpGet("refund-exceptions")]
    public async Task<IReadOnlyList<RefundExceptionResponse>> ListRefunds(
        [FromQuery] RefundExceptionStatus? status, [FromQuery(Name = "store_id")] Guid? storeId, CancellationToken ct) =>
        (await refunds.ListAsync(status, storeId, ct)).Select(r => r.ToResponse()).ToList();

    /// <summary>Logs a refund on a member sale with suggested point changes (BR-V02, BR-V03).</summary>
    [HttpPost("refund-exceptions")]
    [ProducesResponseType<RefundExceptionResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<RefundExceptionResponse>> LogRefund(LogRefundRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created,
            (await refunds.LogAsync(request.TransactionId, request.RefundCents, request.Note, ct)).ToResponse());

    /// <summary>Applies the point changes, with optional overrides (BR-V03 to BR-V05).</summary>
    [HttpPost("refund-exceptions/{id:guid}/approve"), Authorize(Roles = AdminRoles)]
    public async Task<RefundExceptionResponse> ApproveRefund(
        Guid id, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ApproveRefundRequest? request,
        CancellationToken ct) =>
        (await refunds.ApproveAsync(id, request?.ReversePoints, request?.RestorePoints, ct)).ToResponse();

    [HttpPost("refund-exceptions/{id:guid}/reject"), Authorize(Roles = AdminRoles)]
    public async Task<RefundExceptionResponse> RejectRefund(Guid id, CancellationToken ct) =>
        (await refunds.RejectAsync(id, ct)).ToResponse();

    /// <summary>
    /// Checks the ledger invariants for every customer: each lot holds the sum of its entries, only active lots hold
    /// points, and every balance equals the points in active lots. Empty when all hold.
    /// </summary>
    [HttpGet("ledger/check"), Authorize(Roles = AdminReadRoles)]
    public async Task<LedgerCheckResponse> CheckLedger(CancellationToken ct)
    {
        var violations = await program.CheckLedgerAsync(ct);
        return new LedgerCheckResponse(violations.Count == 0,
            violations.Select(v => new LedgerViolationResponse(v.CustomerId, v.LotId, v.Problem)).ToList());
    }

    /// <summary>Program figures for local dates <c>from</c>..<c>to</c> (default the last 30 days). Managers see their store.</summary>
    [HttpGet("reports/summary")]
    public async Task<ReportSummaryResponse> Summary(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery(Name = "store_id")] Guid? storeId, CancellationToken ct) =>
        (await program.SummaryAsync(from, to, storeId, ct)).ToResponse();
}
