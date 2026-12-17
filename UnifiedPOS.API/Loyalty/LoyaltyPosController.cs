using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.API.Loyalty.Contracts;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.API.Loyalty;

/// <summary>
/// The register: identify the member, quote, commit, void. Staff of the organization sign in through the POS login;
/// what each may do at a store follows the POS rules (cashiers and managers their own store: FORBIDDEN_STORE).
/// </summary>
[LoyaltyApi, ApiController, Produces("application/json")]
[Authorize(Roles = "Owner,Admin,Manager,Cashier")]
[Route(LoyaltyApiAttribute.RoutePrefix + "/pos")]
public sealed class LoyaltyPosController(ILoyaltyRegisterService register) : ControllerBase
{
    /// <summary>Finds a member by scanned or typed member code, or by phone (BR-I01, BR-I02). Send exactly one.</summary>
    [HttpGet("customers/lookup")]
    public async Task<CustomerLookupResponse> Lookup(
        [FromQuery(Name = "member_code")] string? memberCode, [FromQuery] string? phone, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(memberCode) == string.IsNullOrWhiteSpace(phone))
        {
            throw new DomainError(ErrorCodes.ValidationError, "Send either member_code or phone.");
        }
        return (await register.LookupAsync(memberCode, phone, ct)).ToResponse();
    }

    /// <summary>Totals, capped redemption (BR-X04) and points to earn. Changes nothing.</summary>
    [HttpPost("transactions/quote")]
    public async Task<QuoteResponse> Quote(QuoteRequest request, CancellationToken ct) =>
        (await register.QuoteAsync(SaleChecks.ToInput(request), ct)).ToResponse();

    /// <summary>
    /// Records the sale: redemption and earned points in one DB transaction (BR-E07). Replaying the same
    /// <c>pos_ref</c> returns the original sale with 200; a different sale under that reference is DUPLICATE_TRANSACTION.
    /// </summary>
    [HttpPost("transactions")]
    [ProducesResponseType<SaleResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<SaleResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SaleResponse>> Commit(CommitSaleRequest request, CancellationToken ct)
    {
        var result = await register.CommitAsync(
            new CommitSaleInput(SaleChecks.ToInput(request), request.PosRef.Trim(), TransactionSource.Realtime), ct);
        var response = result.ToResponse();
        return result.Replayed ? Ok(response) : StatusCode(StatusCodes.Status201Created, response);
    }

    /// <summary>Voids a sale: redeemed points come back, earned points are taken back (BR-V01).</summary>
    [HttpPost("transactions/{id:guid}/void")]
    public async Task<VoidResponse> Void(Guid id, CancellationToken ct) =>
        (await register.VoidAsync(id, ct)).ToResponse();

    /// <summary>A store's sales on a local date (default today), newest first. store_id defaults to the caller's store.</summary>
    [HttpGet("transactions")]
    public async Task<IReadOnlyList<TransactionResponse>> List(
        [FromQuery(Name = "store_id")] Guid? storeId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        (await register.ListForStoreAsync(storeId, date, ct)).Select(s => s.Transaction.ToResponse(s.CustomerName)).ToList();
}
