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
        if (id == Guid.Empty) throw PosException.Invalid("Draft id must be a non-empty UUID.");
        var (register, store, actor) = await CashierRegisterAsync(model.RegisterId, ct);
        var draft = await Repository.FindDraftAsync(id, ct);
        if (draft != null)
        {
            if (draft.DeletedOn.HasValue) throw PosException.Conflict("Draft was deleted and cannot be recreated.");
            if (draft.OrganizationId != OrgId || draft.CashierId != ActorId || draft.StoreId != store.Id || draft.RegisterId != register.Id) throw PosException.Forbidden();
            if (draft.CompletedOn.HasValue) throw PosException.Conflict("Completed sales are immutable.");
            if (draft.Revision != model.ExpectedRevision) throw PosException.Conflict("Draft revision is stale. Reload before saving.");
        }
        else if (model.ExpectedRevision != 0) throw PosException.Conflict("Draft no longer exists.");
        ValidateDraft(model);
        var ids = model.Lines.Select(x => x.ProductId).ToArray();
        var products = await uow.CatalogRepository.ListProductsAsync(x => x.OrganizationId == OrgId && ids.Contains(x.Id) && x.IsActive && x.MergedIntoId == null && x.MinimumAge == 0, ct);
        if (products.Count != ids.Length) throw PosException.Invalid("One or more products are unavailable for general retail checkout.");
        if (draft == null)
        {
            draft = new CheckoutDraft { Id = id, OrganizationId = OrgId, StoreId = store.Id, RegisterId = register.Id, CashierId = ActorId, CashierName = actor.DisplayName == "" ? actor.UserName : actor.DisplayName, RegisterName = register.Name };
            Repository.Add(draft);
        }
        else draft.Revision++;
        draft.Currency = model.Currency;
        draft.TotalCents = model.Lines.Sum(x => checked(x.UnitPriceCents * x.Quantity));
        draft.PlannedCashCents = model.PlannedCashCents;
        draft.PlannedCardCents = model.PlannedCardCents;
        foreach (var old in draft.Lines.Where(x => !ids.Contains(x.ProductId)).ToArray()) { Repository.Remove(old); draft.Lines.Remove(old); }
        foreach (var input in model.Lines)
        {
            var product = products.Single(x => x.Id == input.ProductId);
            var line = draft.Lines.SingleOrDefault(x => x.ProductId == product.Id);
            if (line == null) { line = new CheckoutDraftLine { CheckoutDraftId = id, ProductId = product.Id }; draft.Lines.Add(line); }
            line.Name = product.Name; line.Sku = product.Sku; line.Quantity = input.Quantity; line.UnitPriceCents = input.UnitPriceCents;
        }
        draft.ModifiedOn = DateTime.UtcNow;
        Audit("Alpha.Draft.Saved", id, store.Id);
        return MapDraft(draft);
    }, ct);

    public static void ValidateDraft(DraftInput model)
    {
        if (model.Lines == null || model.Lines.Length is < 1 or > 100 || model.Lines.Any(x => x == null || x.Quantity is < 1 or > 999 || x.UnitPriceCents is < 0 or > 10000000000L) || model.Lines.Select(x => x.ProductId).Distinct().Count() != model.Lines.Length)
            throw PosException.Invalid("Use 1–100 distinct products with quantities from 1 to 999 and valid minor-unit prices.");
        if (!new[] { "PKR", "USD", "EUR", "GBP", "AED", "CAD", "AUD" }.Contains(model.Currency)) throw PosException.Invalid("Unsupported currency.");
        var total = model.Lines.Sum(x => checked(x.UnitPriceCents * x.Quantity));
        if (total > 10000000000L || model.PlannedCashCents < 0 || model.PlannedCardCents < 0 || model.PlannedCashCents > total || model.PlannedCardCents > total || model.PlannedCashCents + model.PlannedCardCents != total)
            throw PosException.Invalid("Local allocation must equal the server-calculated estimate, at most 10,000,000,000 minor units.");
    }

    public Task<ResponseMessage> CompleteDraftAsync(Guid id, RevisionInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Draft.Complete", key, new { id, model }, async () =>
    {
        var draft = await DraftAsync(id, true, ct);
        // The draft identity itself is a second idempotency guard, even with a different operation key.
        if (draft.CompletedOn.HasValue) return MapDraft(draft);
        if (draft.Revision != model.ExpectedRevision) throw PosException.Conflict("Draft revision is stale. Reload before completing.");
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
        x.CompletedOn.HasValue ? "completed" : "draft", "not-processed", "local-entered-price-estimate", x.Revision, x.TotalCents, x.PlannedCashCents, x.PlannedCardCents, x.CreatedOn, x.ModifiedOn, x.CompletedOn,
        x.Lines.Select(l => new DraftLineView(l.ProductId, l.Name, l.Sku, l.Quantity, l.UnitPriceCents)).ToArray());
}
