using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string AutomaticDiscountSource = "automatic";
    public const string CouponDiscountSource = "coupon";
    public const string ManualDiscountSource = "manual";
    public const string CashierDiscountSource = "cashier";
    private const string CashierDiscountName = "Manual discount";
    private const int MaximumActiveDiscounts = 500;
    private static readonly TimeSpan DiscountApprovalLifetime = TimeSpan.FromMinutes(15);

    private sealed record AppliedDiscount(Guid? DiscountId, long? DiscountRevision, string Name, string Source, long AmountCents, string? Reason, Guid? ApprovalId);
    private sealed record DiscountOutcome(AppliedDiscount[] Applied)
    {
        public long TotalCents => Applied.Sum(x => x.AmountCents);
        public static readonly DiscountOutcome None = new([]);
    }

    public async Task<ResponseMessage> DiscountSettingsAsync(Guid organizationId, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (request.Role is not (UserRole.PlatformAdmin or UserRole.Owner or UserRole.Admin)) throw PosException.Forbidden();
        var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
        return ResponseMessage.Ok(new DiscountSettingsView(organization.Id, organization.CashierManualDiscountLimitBasisPoints, organization.DiscountSettingsRevision));
    }

    public Task<ResponseMessage> SaveDiscountSettingsAsync(Guid organizationId, DiscountSettingsInput model, string key, CancellationToken ct) => MutateAsync("Alpha.DiscountSettings.Save", key, new { organizationId, model }, async () =>
    {
        if (request.Role is not (UserRole.Owner or UserRole.Admin)) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        if (model.CashierManualDiscountLimitBasisPoints is < 0 or > 10_000) throw PosException.Invalid("Cashier limit must be 0–10000 basis points.");
        var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
        if (organization.DiscountSettingsRevision != model.ExpectedRevision) throw PosException.Conflict("Discount settings changed. Reload before saving.");
        organization.CashierManualDiscountLimitBasisPoints = model.CashierManualDiscountLimitBasisPoints;
        organization.DiscountSettingsRevision++;
        AuditOrganization(organizationId, "Alpha.DiscountSettings.Saved", organizationId);
        return new DiscountSettingsView(organization.Id, organization.CashierManualDiscountLimitBasisPoints, organization.DiscountSettingsRevision);
    }, ct);

    // Managers approve at the register for one draft; the cashier quotes with the returned approvalId.
    public Task<ResponseMessage> ApproveDiscountAsync(Guid draftId, DiscountApprovalInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Discount.Approve", key, new { draftId, model }, async () =>
    {
        if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        if (draftId == Guid.Empty) throw PosException.Invalid("Draft id must be a non-empty UUID.");
        var reason = model.Reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 200 || model.MaxBasisPoints is < 1 or > 10_000) throw PosException.Invalid("Give a 3–200 character reason and a limit of 1–10000 basis points.");
        var register = await Repository.FindAsync<Register>(x => x.Id == model.RegisterId, ct) ?? throw PosException.Missing();
        var store = await StoreScopeAsync(OrgId, register.LocationId, true, ct);
        if (request.Role == UserRole.Manager && await SelectedStoreAsync(ct) != store.Id) throw PosException.Forbidden();
        var draft = await Repository.FindAsync<CheckoutDraft>(x => x.Id == draftId, ct);
        if (draft != null && (draft.RegisterId != register.Id || draft.CompletedOn.HasValue || draft.DeletedOn.HasValue))
            throw PosException.Conflict("Approvals apply only to an open draft on this register.");
        var approval = new DiscountApproval { OrganizationId = store.OrganizationId, StoreId = store.Id, RegisterId = register.Id, DraftId = draftId, ApprovedBy = ActorId,
            MaxBasisPoints = model.MaxBasisPoints, Reason = reason, ExpiresOn = DateTime.UtcNow.Add(DiscountApprovalLifetime) };
        Repository.Add(approval);
        Audit("Alpha.Discount.ManualApproved", approval.Id, store.Id);
        return new DiscountApprovalView(approval.Id, draftId, store.Id, register.Id, approval.MaxBasisPoints, approval.ExpiresOn);
    }, ct);

    private async Task<DiscountOutcome> ResolveDiscountsAsync(Guid draftId, QuoteInput model, Location store, PricedLine[] lines, CancellationToken ct)
    {
        var coupon = string.IsNullOrWhiteSpace(model.CouponCode) ? null : model.CouponCode.Trim().ToUpperInvariant();
        if (coupon != null && model.DiscountId.HasValue) throw PosException.Invalid("Apply either a coupon or a selected discount, not both.");
        var gross = lines.Aggregate(0L, (sum, x) => checked(sum + checked(x.UnitPriceCents * x.Quantity)));
        var applied = new List<AppliedDiscount>();
        var configured = await ConfiguredDiscountAsync(model, store, lines, coupon, ct);
        if (configured != null) applied.Add(configured);
        if (model.ManualDiscount != null) applied.Add(await CashierDiscountAsync(draftId, model, gross - (configured?.AmountCents ?? 0), gross, ct));
        return applied.Count == 0 ? DiscountOutcome.None : new([.. applied]);
    }

    // Explicit selections (coupon or a manual-method discount) take precedence; otherwise the best automatic discount applies.
    private async Task<AppliedDiscount?> ConfiguredDiscountAsync(QuoteInput model, Location store, PricedLine[] lines, string? coupon, CancellationToken ct)
    {
        var rows = await Repository.ListAsync<DiscountConfiguration, DiscountConfiguration>(x => x.OrganizationId == OrgId && x.State == DiscountEngine.ActiveState, x => x, MaximumActiveDiscounts, ct);
        var candidates = rows.Select(row => (Row: row, Value: ReadDiscountConfiguration(row.ConfigurationJson))).ToArray();
        var explicitSource = coupon != null ? CouponDiscountSource : model.DiscountId.HasValue ? ManualDiscountSource : null;
        if (explicitSource != null)
        {
            var match = candidates.SingleOrDefault(c => coupon != null
                ? c.Value.Application.Method == "coupon" && c.Row.Coupon == coupon
                : c.Value.Application.Method == "manual" && c.Row.Id == model.DiscountId);
            if (match.Row == null) throw PosException.Invalid(coupon != null ? "Coupon is not recognised or not active." : "Selected discount is not active for manual application.");
            candidates = [match];
        }
        else candidates = candidates.Where(c => c.Value.Application.Method == "automatic").ToArray();
        if (candidates.Length == 0) return null;

        var exclusions = ReadPolicyProducts(await FindDiscountPolicyAsync(OrgId, ct)).ToHashSet();
        var cart = lines.Select(x => new DiscountEngine.CartLine(x.Product.Id, x.Product.CategoryId, x.Quantity, x.UnitPriceCents)).ToArray();
        var now = DateTimeOffset.UtcNow;
        var best = candidates
            .Where(c => c.Row.Currency == model.Currency && DiscountEngine.UnsupportedFeatures(c.Value).Count == 0 && DiscountEngine.IsAvailable(c.Value, store.Id, now))
            .Select(c => (c.Row, c.Value, Saving: DiscountEngine.Saving(c.Value, cart, exclusions)))
            .Where(c => c.Saving > 0)
            .OrderByDescending(c => c.Saving).ThenByDescending(c => c.Value.Combination.Priority).ThenBy(c => c.Row.Id)
            .FirstOrDefault();
        if (best.Row == null)
            return explicitSource == null ? null : throw PosException.Invalid("The discount does not apply to this cart, store, currency or time.");
        return new(best.Row.Id, best.Row.Revision, best.Row.Name, explicitSource ?? AutomaticDiscountSource, best.Saving, null, null);
    }

    private async Task<AppliedDiscount> CashierDiscountAsync(Guid draftId, QuoteInput model, long remaining, long gross, CancellationToken ct)
    {
        if (request.Role != UserRole.Cashier) throw PosException.Forbidden();
        var manual = model.ManualDiscount!;
        var reason = manual.Reason?.Trim() ?? "";
        if (manual.AmountCents.HasValue == manual.BasisPoints.HasValue) throw PosException.Invalid("Give exactly one of amountCents or basisPoints for a manual discount.");
        if (reason.Length is < 3 or > 200) throw PosException.Invalid("A manual discount needs a 3–200 character reason.");
        if (manual.BasisPoints is < 1 or > 10_000) throw PosException.Invalid("Manual discount basis points must be 1–10000.");
        var amount = manual.AmountCents ?? DiscountEngine.Share(remaining, manual.BasisPoints!.Value);
        if (amount < 1 || amount > remaining) throw PosException.Invalid("Manual discount must be positive and cannot exceed the remaining sale amount.");

        var effective = DiscountEngine.BasisPointsOf(amount, gross);
        var organization = await Repository.FindAsync<Organization>(x => x.Id == OrgId, ct) ?? throw PosException.Missing();
        if (effective <= organization.CashierManualDiscountLimitBasisPoints)
            return new(null, null, CashierDiscountName, CashierDiscountSource, amount, reason, null);
        if (manual.ApprovalId is not Guid approvalId)
            throw new PosException(403, "Manual discount exceeds the cashier limit; a manager approval is required.");
        var approval = await Repository.FindAsync<DiscountApproval>(x => x.Id == approvalId && x.OrganizationId == OrgId && x.DraftId == draftId && x.RegisterId == model.RegisterId, ct)
            ?? throw PosException.Invalid("Approval does not belong to this draft and register.");
        if (approval.UsedOn.HasValue || approval.ExpiresOn <= DateTime.UtcNow) throw PosException.Conflict("Approval has expired or was already used. Ask a manager to approve again.");
        if (effective > approval.MaxBasisPoints) throw new PosException(403, "Manual discount exceeds the approved limit.");
        return new(null, null, CashierDiscountName, CashierDiscountSource, amount, reason, approval.Id);
    }

    private void ReplaceDraftDiscounts(CheckoutDraft draft, DiscountOutcome outcome)
    {
        foreach (var old in draft.Discounts.ToArray()) { Repository.Remove(old); draft.Discounts.Remove(old); }
        foreach (var x in outcome.Applied)
            draft.Discounts.Add(new CheckoutDraftDiscount { CheckoutDraftId = draft.Id, DiscountId = x.DiscountId, DiscountRevision = x.DiscountRevision, Name = x.Name, Source = x.Source, AmountCents = x.AmountCents, Reason = x.Reason, ApprovalId = x.ApprovalId });
        draft.DiscountCents = outcome.TotalCents;
    }

    // A discount that ended or changed since save, or an expired approval, must be re-quoted rather than silently honoured.
    private async Task ConfirmDraftDiscountsAsync(CheckoutDraft draft, CancellationToken ct)
    {
        foreach (var applied in draft.Discounts)
        {
            if (applied.DiscountId is Guid discountId && !await Repository.AnyAsync<DiscountConfiguration>(x => x.Id == discountId && x.OrganizationId == draft.OrganizationId && x.State == DiscountEngine.ActiveState && x.Revision == applied.DiscountRevision, ct))
                throw PosException.Conflict("A discount on this sale changed or ended. Request a new quote and save before completing.");
            if (applied.ApprovalId is not Guid approvalId) continue;
            var approval = await Repository.FindAsync<DiscountApproval>(x => x.Id == approvalId, ct) ?? throw PosException.Missing();
            if (approval.UsedOn.HasValue || approval.ExpiresOn <= DateTime.UtcNow) throw PosException.Conflict("Manual discount approval expired. Ask a manager to approve again, re-quote and save.");
            approval.UsedOn = DateTime.UtcNow;
        }
    }

    private static AppliedDiscountView[] MapDiscounts(IEnumerable<CheckoutDraftDiscount> discounts) =>
        discounts.OrderBy(x => x.Source).Select(x => new AppliedDiscountView(x.DiscountId, x.DiscountRevision, x.Name, x.Source, x.AmountCents, x.Reason)).ToArray();

    private static AppliedDiscountView[] MapDiscounts(DiscountOutcome outcome) =>
        outcome.Applied.OrderBy(x => x.Source).Select(x => new AppliedDiscountView(x.DiscountId, x.DiscountRevision, x.Name, x.Source, x.AmountCents, x.Reason)).ToArray();
}
