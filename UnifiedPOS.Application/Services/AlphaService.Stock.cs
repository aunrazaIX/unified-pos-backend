using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string SaleStockReason = "sale";
    private static readonly string[] AdjustmentReasons = ["received", "damaged", "count", "other"];

    public async Task<ResponseMessage> StockAsync(Guid storeId, StockQuery query, Pagination page, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        var search = string.IsNullOrWhiteSpace(page.SearchString) ? null : page.SearchString.Trim();
        return ResponseMessage.Ok(await Repository.StockAsync(store.OrganizationId, storeId, search, query.LowStockOnly, page, ct));
    }

    public Task<ResponseMessage> AdjustStockAsync(Guid storeId, StockAdjustmentInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Stock.Adjust", key, new { storeId, model }, async () =>
    {
        var store = await StockAdministrationStoreAsync(storeId, ct);
        var product = await StockProductAsync(store.OrganizationId, model.ProductId, ct);
        if (model.QuantityDelta == 0 || Math.Abs(model.QuantityDelta) > MaximumStockDelta) throw PosException.Invalid("quantityDelta must be a non-zero integer of at most 1,000,000.");
        if (!AdjustmentReasons.Contains(model.Reason)) throw PosException.Invalid("Reason must be received, damaged, count or other.");
        var note = model.Note?.Trim() ?? "";
        if (note.Length > 500) throw PosException.Invalid("Note must be at most 500 characters.");
        var stock = await StockRowAsync(storeId, product.Id, ct);
        var onHand = stock.Quantity + model.QuantityDelta;
        // Only sales may drive stock negative; a manual adjustment must leave a physically possible count.
        if (onHand < 0) throw PosException.Conflict("Adjustment would make on-hand stock negative.");
        stock.Quantity = onHand;
        stock.ModifiedOn = DateTime.UtcNow;
        Repository.Add(new StockMovement { OrganizationId = store.OrganizationId, StoreId = storeId, ProductId = product.Id, QuantityDelta = model.QuantityDelta,
            ResultingOnHand = onHand, Reason = model.Reason, Note = note, ActorId = ActorId });
        AuditOrganization(store.OrganizationId, "Alpha.Stock.Adjusted", product.Id, storeId, model.Reason);
        return MapStock(product, stock);
    }, ct);

    public Task<ResponseMessage> SetReorderLevelAsync(Guid storeId, Guid productId, ReorderLevelInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Stock.ReorderLevel", key, new { storeId, productId, model }, async () =>
    {
        var store = await StockAdministrationStoreAsync(storeId, ct);
        var product = await StockProductAsync(store.OrganizationId, productId, ct);
        if (model.ReorderLevel is < 0 or > MaximumReorderLevel) throw PosException.Invalid("reorderLevel must be 0–1,000,000.");
        var stock = await StockRowAsync(storeId, product.Id, ct);
        stock.ReorderLevel = model.ReorderLevel;
        stock.ModifiedOn = DateTime.UtcNow;
        AuditOrganization(store.OrganizationId, "Alpha.Stock.ReorderLevelSet", product.Id, storeId);
        return MapStock(product, stock);
    }, ct);

    public async Task<ResponseMessage> StockMovementsAsync(Guid storeId, StockMovementQuery query, Pagination page, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        return ResponseMessage.Ok(await Repository.PageAsync<StockMovement, StockMovementView>(x => x.StoreId == storeId && (query.ProductId == null || x.ProductId == query.ProductId),
            x => new StockMovementView(x.Id, x.ProductId, x.QuantityDelta, x.ResultingOnHand, x.Reason, x.Note, x.ActorId, x.DraftId, x.CreatedOn), page, ct));
    }

    public async Task<ResponseMessage> CatalogSummaryAsync(Guid organizationId, Guid? storeId, CancellationToken ct)
    {
        await CatalogReadScopeAsync(organizationId, storeId, ct);
        var sellable = (System.Linq.Expressions.Expression<Func<Product, bool>>)(x => x.OrganizationId == organizationId && x.MergedIntoId == null && x.MinimumAge == 0);
        var total = await Repository.CountAsync(sellable, ct);
        var pending = await Repository.CountAsync<Product>(x => x.OrganizationId == organizationId && x.MergedIntoId == null && x.MinimumAge == 0 && x.SyncedOn == null, ct);
        var unpriced = await Repository.CountAsync<Product>(x => x.OrganizationId == organizationId && x.MergedIntoId == null && x.MinimumAge == 0 && x.PriceCents == null, ct);
        var stock = await Repository.StockCountsAsync(organizationId, storeId, ct);
        return ResponseMessage.Ok(new CatalogSummaryView(organizationId, storeId, total, pending, total - pending, unpriced, stock.Low, stock.Out));
    }

    // Completion decrements store stock for every line in the same transaction; sales may take stock negative.
    private async Task DecrementStockAsync(CheckoutDraft draft, CancellationToken ct)
    {
        var ids = draft.Lines.Select(x => x.ProductId).ToArray();
        var rows = (await Repository.TrackedListAsync<StoreStock>(x => x.LocationId == draft.StoreId && ids.Contains(x.ProductId), ct)).ToDictionary(x => x.ProductId);
        foreach (var line in draft.Lines)
        {
            if (!rows.TryGetValue(line.ProductId, out var stock))
            {
                stock = new StoreStock { LocationId = draft.StoreId, ProductId = line.ProductId };
                Repository.Add(stock);
                rows[line.ProductId] = stock;
            }
            stock.Quantity -= line.Quantity;
            stock.ModifiedOn = DateTime.UtcNow;
            Repository.Add(new StockMovement { OrganizationId = draft.OrganizationId, StoreId = draft.StoreId, ProductId = line.ProductId, QuantityDelta = -line.Quantity,
                ResultingOnHand = stock.Quantity, Reason = SaleStockReason, ActorId = ActorId, DraftId = draft.Id });
        }
    }

    private async Task<Location> StockAdministrationStoreAsync(Guid storeId, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        return await StoreScopeAsync(store.OrganizationId, storeId, true, ct);
    }

    private async Task<Product> StockProductAsync(Guid organizationId, Guid productId, CancellationToken ct) =>
        await Repository.FindAsync<Product>(x => x.Id == productId && x.OrganizationId == organizationId && x.MergedIntoId == null && x.MinimumAge == 0, ct) ?? throw PosException.Missing();

    private async Task<StoreStock> StockRowAsync(Guid storeId, Guid productId, CancellationToken ct)
    {
        var stock = await Repository.FindAsync<StoreStock>(x => x.LocationId == storeId && x.ProductId == productId, ct);
        if (stock != null) return stock;
        stock = new StoreStock { LocationId = storeId, ProductId = productId };
        Repository.Add(stock);
        return stock;
    }

    private async Task CatalogReadScopeAsync(Guid organizationId, Guid? storeId, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (storeId.HasValue) await StoreScopeAsync(organizationId, storeId.Value, false, ct);
        if (request.Role == UserRole.Manager) await StoreScopeAsync(organizationId, await SelectedStoreAsync(ct), false, ct);
        if (request.Role == UserRole.Cashier)
        {
            var actor = await ActorAsync(ct);
            if (actor.Locations.Count != 1) throw PosException.Forbidden();
            await StoreScopeAsync(organizationId, actor.Locations.Single().LocationId, false, ct);
        }
    }

    private static StockView MapStock(Product product, StoreStock stock) =>
        new(product.Id, product.Name, product.Sku, product.Barcode, stock.Quantity, stock.ReorderLevel, StockRules.Status(stock.Quantity, stock.ReorderLevel), stock.ModifiedOn);
}
