using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public async Task<ResponseMessage> DraftsAsync(Guid organizationId, Guid? storeId, bool completed, Pagination page, CancellationToken ct)
    {
        var scope = await ActivityScopeAsync(organizationId, storeId, ct);
        // Compose expression trees so all scope and status filtering executes in SQL.
        var parameter = scope.Parameters[0];
        var status = System.Linq.Expressions.Expression.NotEqual(
            System.Linq.Expressions.Expression.Property(parameter, nameof(CheckoutDraft.CompletedOn)),
            System.Linq.Expressions.Expression.Constant(null, typeof(DateTime?)));
        var filter = System.Linq.Expressions.Expression.Lambda<Func<CheckoutDraft, bool>>(
            System.Linq.Expressions.Expression.AndAlso(scope.Body, completed ? status : System.Linq.Expressions.Expression.Not(status)), parameter);
        return ResponseMessage.Ok(await Repository.DraftsAsync(filter, page, ct));
    }

    public async Task<ResponseMessage> ActivityAsync(Guid organizationId, Guid? storeId, CancellationToken ct) =>
        ResponseMessage.Ok(await Repository.ActivityAsync(await ActivityScopeAsync(organizationId, storeId, ct), ct));

    private async Task<CheckoutDraft> DraftAsync(Guid id, bool owner, CancellationToken ct)
    {
        var draft = await Repository.FindDraftAsync(id, ct) ?? throw PosException.Missing();
        var scope = await ActivityScopeAsync(draft.OrganizationId, draft.StoreId, ct);
        if (!scope.Compile()(draft)) throw PosException.Forbidden();
        if (owner)
        {
            await CashierRegisterAsync(draft.RegisterId, ct);
            if (draft.CashierId != ActorId) throw PosException.Forbidden();
        }
        return draft;
    }

    public async Task<ResponseMessage> InspectDraftAsync(Guid id, CancellationToken ct) => ResponseMessage.Ok(MapDraft(await DraftAsync(id, false, ct)));

    public Task<ResponseMessage> SaveDraftAsync(Guid id, DraftInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Draft.Save", key, new { id, model }, async () =>
    {
        var (register, store, actor) = await CashierRegisterAsync(model.RegisterId, ct);
        var draft = await EditableDraftAsync(id, model, store, ct);
        var lines = await PriceLinesAsync(model, store, ct);
        var amounts = CalculateTotals(lines, store);
        if (model.QuoteId.HasValue)
        {
            var quote = await Repository.FindAsync<CheckoutQuote>(x => x.Id == model.QuoteId.Value, ct);
            if (quote == null || quote.CashierId != ActorId || quote.RegisterId != register.Id || quote.DraftId != id ||
                quote.ExpiresOn <= DateTime.UtcNow || quote.Fingerprint != QuoteFingerprint(id, model, store, lines))
                throw PosException.Conflict("Quote is stale or does not match this checkout. Request a new quote and review totals before saving.");
        }
        else if (store.TaxEnabled || store.TaxConfigurationRevision != 0 || draft?.AppliedTaxConfigurationRevision > 0)
            throw PosException.Conflict("A current server quote is required. Request a quote and review totals before saving.");
        ValidateAllocation(model, amounts.TotalCents);
        var ids = model.Lines.Select(x => x.ProductId).ToArray();
        if (draft == null)
        {
            draft = new CheckoutDraft { Id = id, OrganizationId = OrgId, StoreId = store.Id, RegisterId = register.Id, CashierId = ActorId, CashierName = actor.DisplayName == "" ? actor.UserName : actor.DisplayName, RegisterName = register.Name };
            Repository.Add(draft);
        }
        else draft.Revision++;
        draft.Currency = model.Currency;
        draft.SubtotalCents = amounts.SubtotalCents;
        draft.TaxAmountCents = amounts.TaxAmountCents;
        draft.TotalCents = amounts.TotalCents;
        draft.TaxEnabled = amounts.TaxEnabled;
        draft.TaxRateBasisPoints = amounts.TaxRateBasisPoints;
        draft.TaxMode = amounts.TaxMode;
        draft.AppliedTaxConfigurationRevision = store.TaxConfigurationRevision;
        draft.PlannedCashCents = model.PlannedCashCents;
        draft.PlannedCardCents = model.PlannedCardCents;
        foreach (var old in draft.Lines.Where(x => !ids.Contains(x.ProductId)).ToArray()) { Repository.Remove(old); draft.Lines.Remove(old); }
        foreach (var priced in lines)
        {
            var product = priced.Product;
            var line = draft.Lines.SingleOrDefault(x => x.ProductId == product.Id);
            if (line == null) { line = new CheckoutDraftLine { CheckoutDraftId = id, ProductId = product.Id }; draft.Lines.Add(line); }
            line.Name = product.Name; line.Sku = product.Sku; line.Quantity = priced.Quantity; line.UnitPriceCents = priced.UnitPriceCents;
            line.ServerPriceCents = priced.ServerPriceCents; line.PriceSource = priced.PriceSource; line.PriceOverrideReason = priced.PriceOverrideReason;
        }
        draft.ModifiedOn = DateTime.UtcNow;
        Audit("Alpha.Draft.Saved", id, store.Id);
        return MapDraft(draft);
    }, ct);

    public Task<ResponseMessage> QuoteDraftAsync(Guid id, QuoteInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Draft.Quote", key, new { id, model }, async () =>
    {
        var (register, store, _) = await CashierRegisterAsync(model.RegisterId, ct);
        await EditableDraftAsync(id, model, store, ct);
        var lines = await PriceLinesAsync(model, store, ct);
        var amounts = CalculateTotals(lines, store);
        var quote = new CheckoutQuote { DraftId = id, CashierId = ActorId, RegisterId = register.Id,
            Fingerprint = QuoteFingerprint(id, model, store, lines), ExpiresOn = DateTime.UtcNow.AddMinutes(15) };
        Repository.Add(quote);
        return new QuoteView(quote.Id, id, register.Id, store.Id, model.Currency, model.ExpectedRevision, quote.ExpiresOn,
            amounts.SubtotalCents, amounts.TaxAmountCents, amounts.TotalCents, amounts.TaxEnabled, amounts.TaxRateBasisPoints, amounts.TaxMode, store.TaxConfigurationRevision,
            lines.Select(x => new QuoteLineView(x.Product.Id, x.Quantity, x.UnitPriceCents, x.ServerPriceCents, x.PriceSource, checked(x.UnitPriceCents * x.Quantity))).ToArray());
    }, ct);

    private async Task<CheckoutDraft?> EditableDraftAsync(Guid id, QuoteInput model, Location store, CancellationToken ct)
    {
        if (id == Guid.Empty) throw PosException.Invalid("Draft id must be a non-empty UUID.");
        if (model.ExpectedRevision < 0) throw PosException.Invalid("Draft revision must be nonnegative.");
        var draft = await Repository.FindDraftAsync(id, ct);
        if (draft == null)
        {
            if (model.ExpectedRevision != 0) throw PosException.Conflict("Draft no longer exists.");
            return null;
        }
        if (draft.OrganizationId != OrgId || draft.CashierId != ActorId || draft.StoreId != store.Id || draft.RegisterId != model.RegisterId) throw PosException.Forbidden();
        if (draft.DeletedOn.HasValue) throw PosException.Conflict("Draft was deleted and cannot be recreated.");
        if (draft.CompletedOn.HasValue) throw PosException.Conflict("Completed sales are immutable.");
        if (draft.Revision != model.ExpectedRevision) throw PosException.Conflict("Draft revision is stale. Reload before quoting or saving.");
        return draft;
    }

    private async Task<List<Product>> QuoteProductsAsync(QuoteInput model, CancellationToken ct)
    {
        var ids = model.Lines.Select(x => x.ProductId).ToArray();
        var products = await uow.CatalogRepository.ListProductsAsync(x => x.OrganizationId == OrgId && ids.Contains(x.Id) && x.IsActive && x.MergedIntoId == null && x.MinimumAge == 0, ct);
        if (products.Count != ids.Length) throw PosException.Invalid("One or more products are unavailable for general retail checkout.");
        return products;
    }

    // Resolved server prices are part of the fingerprint, so a catalog or store price change invalidates outstanding quotes.
    private static string QuoteFingerprint(Guid id, QuoteInput model, Location store, PricedLine[] lines) => OperationHash.Of(new
    {
        DraftId = id, model.RegisterId, model.Currency, model.ExpectedRevision, StoreId = store.Id, store.OrganizationId,
        store.TaxEnabled, store.TaxRateBasisPoints, store.TaxMode, store.TaxConfigurationRevision,
        Lines = lines.OrderBy(x => x.Product.Id).Select(x => new { ProductId = x.Product.Id, x.Quantity, x.UnitPriceCents, x.ServerPriceCents, x.PriceSource, x.PriceOverrideReason }).ToArray()
    });

    private static void ValidateLines(QuoteInput model)
    {
        if (model.Lines == null || model.Lines.Length is < 1 or > MaximumCartLines || model.Lines.Any(x => x == null || x.ProductId == Guid.Empty || x.Quantity is < 1 or > 999 || x.UnitPriceCents is < 0 or > AlphaTaxCalculator.MaximumAmountCents || x.PriceOverrideReason?.Length > 200) || model.Lines.Select(x => x.ProductId).Distinct().Count() != model.Lines.Length)
            throw PosException.Invalid("Use 1–100 distinct products with quantities from 1 to 999 and valid minor-unit prices.");
        if (!new[] { "PKR", "USD", "EUR", "GBP", "AED", "CAD", "AUD" }.Contains(model.Currency)) throw PosException.Invalid("Unsupported currency.");
    }

    private static TaxAmounts CalculateTotals(PricedLine[] lines, Location store) => CalculateTotals(lines.Select(x => (x.UnitPriceCents, x.Quantity)), store);

    private static TaxAmounts CalculateTotals(IEnumerable<(long UnitPriceCents, int Quantity)> lines, Location store)
    {
        // Input bounds limit the sum to less than 10^15; checked arithmetic remains a second guard.
        var gross = lines.Aggregate(0L, (sum, line) => checked(sum + checked(line.UnitPriceCents * line.Quantity)));
        return AlphaTaxCalculator.Calculate(gross, store.TaxEnabled, store.TaxRateBasisPoints, store.TaxMode);
    }

    public static void ValidateDraft(DraftInput model)
    {
        ValidateLines(model);
        ValidateAllocation(model, CalculateTotals(model.Lines.Select(x => (x.UnitPriceCents ?? 0, x.Quantity)), new Location()).TotalCents);
    }

    public const string CatalogCalculationBasis = "server-catalog-price";
    public const string OverrideCalculationBasis = "includes-price-override";

    private static void ValidateAllocation(DraftInput model, long total)
    {
        if (model.PlannedCashCents < 0 || model.PlannedCardCents < 0 || model.PlannedCashCents > total || model.PlannedCardCents > total || checked(model.PlannedCashCents + model.PlannedCardCents) != total)
            throw PosException.Invalid("Local allocation must equal the server-calculated total, at most 10,000,000,000 minor units.");
    }

    public Task<ResponseMessage> CompleteDraftAsync(Guid id, RevisionInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Draft.Complete", key, new { id, model }, async () =>
    {
        var draft = await DraftAsync(id, true, ct);
        // The draft identity itself is a second idempotency guard, even with a different operation key.
        if (draft.CompletedOn.HasValue) return MapDraft(draft);
        if (draft.Revision != model.ExpectedRevision) throw PosException.Conflict("Draft revision is stale. Reload before completing.");
        var (_, store, _) = await CashierRegisterAsync(draft.RegisterId, ct);
        if (store.TaxConfigurationRevision != draft.AppliedTaxConfigurationRevision || store.TaxEnabled != draft.TaxEnabled ||
            (store.TaxEnabled ? store.TaxRateBasisPoints : 0) != draft.TaxRateBasisPoints || store.TaxMode != draft.TaxMode)
            throw PosException.Conflict("Store tax settings changed. Request a new quote, review totals and save the draft before completing.");
        draft.CompletedOn = DateTime.UtcNow;
        draft.ModifiedOn = draft.CompletedOn.Value;
        draft.Revision++;
        Audit("Alpha.Sale.CompletedLocally", id, draft.StoreId);
        return MapDraft(draft);
    }, ct);

    public Task<ResponseMessage> DeleteDraftAsync(Guid id, RevisionInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Draft.Delete", key, new { id, model }, async () =>
    {
        var draft = await DraftAsync(id, request.Role == UserRole.Cashier, ct);
        if (request.Role is not (UserRole.Cashier or UserRole.Manager)) throw PosException.Forbidden();
        if (draft.CompletedOn.HasValue) throw PosException.Conflict("Completed sales are immutable.");
        if (draft.Revision != model.ExpectedRevision) throw PosException.Conflict("Draft revision is stale.");
        draft.DeletedOn = DateTime.UtcNow;
        draft.Revision++;
        Audit("Alpha.Draft.Deleted", id, draft.StoreId);
        return null;
    }, ct);

    private static DraftView MapDraft(CheckoutDraft x) => new(x.Id, x.OrganizationId, x.StoreId, x.RegisterId, x.CashierId, x.CashierName, x.RegisterName, x.Currency,
        x.CompletedOn.HasValue ? "completed" : "draft", "not-processed", x.Lines.Any(l => l.PriceSource == OverridePriceSource) ? OverrideCalculationBasis : CatalogCalculationBasis, x.Revision, x.TotalCents, x.PlannedCashCents, x.PlannedCardCents, x.CreatedOn, x.ModifiedOn, x.CompletedOn,
        x.Lines.Select(l => new DraftLineView(l.ProductId, l.Name, l.Sku, l.Quantity, l.UnitPriceCents, l.PriceSource, l.ServerPriceCents, l.PriceOverrideReason)).ToArray(), x.SubtotalCents, x.TaxAmountCents, x.TaxEnabled, x.TaxRateBasisPoints, x.TaxMode, x.AppliedTaxConfigurationRevision);
}
