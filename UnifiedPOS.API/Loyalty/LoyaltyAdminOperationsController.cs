using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.API.Loyalty.Contracts;
using UnifiedPOS.Application.Interfaces.ServiceInterface;

namespace UnifiedPOS.API.Loyalty;

/// <summary>Raffles, promotions and the daily jobs. Owners and admins change them; platform admins may read.</summary>
[LoyaltyApi, ApiController, Produces("application/json")]
[Authorize(Roles = LoyaltyAdminController.AdminReadRoles)]
[Route(LoyaltyApiAttribute.RoutePrefix + "/admin")]
public sealed class LoyaltyAdminOperationsController(
    ILoyaltyRaffleAdminService raffles,
    ILoyaltyPromotionAdminService promotions,
    ILoyaltyProgramAdminService program) : ControllerBase
{
    /// <summary>Raffle periods, newest first, with pool and winners.</summary>
    [HttpGet("raffles")]
    public async Task<IReadOnlyList<RaffleResponse>> ListRaffles(CancellationToken ct) =>
        (await raffles.ListAsync(ct)).Select(r => r.ToResponse()).ToList();

    /// <summary>The period's participants with their expired points and entries, most entries first.</summary>
    [HttpGet("raffles/{id:guid}/entries")]
    public async Task<IReadOnlyList<RaffleEntryResponse>> ListRaffleEntries(Guid id, CancellationToken ct) =>
        (await raffles.EntriesAsync(id, ct)).Select(e => e.ToResponse()).ToList();

    /// <summary>Draws an ended period (BR-F04 to BR-F07): RAFFLE_NOT_READY while open, RAFFLE_ALREADY_DRAWN after.</summary>
    [HttpPost("raffles/{id:guid}/draw"), Authorize(Roles = LoyaltyAdminController.AdminRoles)]
    public async Task<RaffleResponse> Draw(Guid id, CancellationToken ct) =>
        (await raffles.DrawAsync(id, ct)).ToResponse();

    /// <summary>All promotions, newest first, including inactive and past ones.</summary>
    [HttpGet("promotions")]
    public async Task<IReadOnlyList<PromotionResponse>> ListPromotions(CancellationToken ct) =>
        (await promotions.ListAsync(ct)).Select(p => p.ToResponse()).ToList();

    [HttpGet("promotions/{id:guid}")]
    public async Task<PromotionResponse> GetPromotion(Guid id, CancellationToken ct) =>
        (await promotions.GetAsync(id, ct)).ToResponse();

    /// <summary>Mirrors a Modisoft promotion (BR-M01) at pilot stores (BR-M04).</summary>
    [HttpPost("promotions"), Authorize(Roles = LoyaltyAdminController.AdminRoles)]
    [ProducesResponseType<PromotionResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<PromotionResponse>> CreatePromotion(PromotionRequest request, CancellationToken ct)
    {
        var promotion = await promotions.CreateAsync(request.ToInput(), ct);
        return CreatedAtAction(nameof(GetPromotion), new { id = promotion.Id }, promotion.ToResponse());
    }

    [HttpPut("promotions/{id:guid}"), Authorize(Roles = LoyaltyAdminController.AdminRoles)]
    public async Task<PromotionResponse> UpdatePromotion(Guid id, PromotionRequest request, CancellationToken ct) =>
        (await promotions.UpdateAsync(id, request.ToInput(), ct)).ToResponse();

    /// <summary>Deactivates the promotion.</summary>
    [HttpDelete("promotions/{id:guid}"), Authorize(Roles = LoyaltyAdminController.AdminRoles)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeletePromotion(Guid id, CancellationToken ct)
    {
        await promotions.DeactivateAsync(id, ct);
        return NoContent();
    }

    /// <summary>Runs <c>expire_points</c>, <c>send_expiry_reminders</c> or <c>close_raffle_periods</c> for the organization now.</summary>
    [HttpPost("jobs/{name}/run"), Authorize(Roles = LoyaltyAdminController.AdminRoles)]
    public async Task<JobRunResponse> RunJob(string name, CancellationToken ct) =>
        (await program.RunJobAsync(name, ct)).ToResponse();
}
