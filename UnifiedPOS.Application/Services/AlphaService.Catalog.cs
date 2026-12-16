using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public static string NormalizeName(string name)
    {
        var decomposed = name.Normalize(System.Text.NormalizationForm.FormKD);
        var text = new System.Text.StringBuilder();
        foreach (var rune in decomposed.EnumerateRunes())
        {
            if (System.Text.Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            text.Append(System.Text.Rune.IsLetterOrDigit(rune) ? rune.ToString().ToUpperInvariant() : " ");
        }
        return string.Join(' ', text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
    }

    public async Task<ResponseMessage> CategoriesAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (request.Role == UserRole.Manager)
            await StoreScopeAsync(organizationId, await SelectedStoreAsync(ct), false, ct);
        if (request.Role == UserRole.Cashier)
        {
            var actor = await ActorAsync(ct);
            if (actor.Locations.Count != 1) throw PosException.Forbidden();
            await StoreScopeAsync(organizationId, actor.Locations.Single().LocationId, false, ct);
        }
        return ResponseMessage.Ok(await Repository.CategoriesAsync(organizationId, page, ct));
    }

    public async Task<ResponseMessage> ProductsAsync(Guid organizationId, Guid? storeId, string status, Pagination page, CancellationToken ct)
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
        if (status is not ("pending" or "synced")) throw PosException.Invalid("Status must be pending or synced.");
        var synced = status == "synced";
        return ResponseMessage.Ok(await Repository.PageAsync<Product, ProductView>(x => x.OrganizationId == organizationId && x.MergedIntoId == null &&
            (!storeId.HasValue || x.SubmittedAtLocationId == storeId) && (synced ? x.SyncedOn != null : x.SyncedOn == null) &&
            (page.SearchString == null || x.Name.Contains(page.SearchString) || x.Sku.Contains(page.SearchString) || x.Barcode == page.SearchString),
            x => new ProductView(x.Id, x.OrganizationId, x.SubmittedAtLocationId, x.Name, x.Sku, x.Barcode, x.Category.Name, x.Description, x.SyncedOn == null ? "pending" : "synced", x.CreatedOn, x.PendingReview ? "pending" : x.ReviewedOn != null && x.ReviewedBy != null ? (x.IsActive ? "approved" : "rejected") : "not-required", x.PriceCents, x.Currency, x.Revision, x.IsActive), page, ct));
    }

    public async Task<ResponseMessage> ProductAsync(Guid id, CancellationToken ct) => ResponseMessage.Ok(await ProductViewAsync(id, ct));

    private async Task<ProductView> ProductViewAsync(Guid id, CancellationToken ct)
    {
        var product = await Repository.FindAsync<Product>(x => x.Id == id, ct) ?? throw PosException.Missing();
        await OrganizationScopeAsync(product.OrganizationId, ct);
        if (request.Role == UserRole.Manager) await StoreScopeAsync(OrgId, await SelectedStoreAsync(ct), false, ct);
        if (request.Role == UserRole.Cashier)
        {
            var actor = await ActorAsync(ct);
            if (actor.Locations.Count != 1) throw PosException.Forbidden();
            await StoreScopeAsync(OrgId, actor.Locations.Single().LocationId, false, ct);
        }
        var category = await Repository.FindAsync<Category>(x => x.Id == product.CategoryId && x.OrganizationId == product.OrganizationId, ct);
        return WithCost(MapProduct(product, category?.Name ?? ""), product);
    }

    // Unit cost is commercially sensitive: only administrators and managers see it.
    private ProductView WithCost(ProductView view, Product product) => request.Role == UserRole.Cashier ? view : view with { CostCents = product.CostCents };

    public async Task<ResponseMessage> LookupProductAsync(Guid registerId, string code, CancellationToken ct)
    {
        var (_, store, _) = await CashierRegisterAsync(registerId, ct);
        if (string.IsNullOrWhiteSpace(code) || code.Length > 64) throw PosException.Invalid("Enter a barcode or SKU of at most 64 characters.");
        code = code.Trim().ToUpperInvariant();
        var matches = await Repository.PageAsync<Product, Guid>(x => x.OrganizationId == OrgId && (x.Barcode == code || x.Sku == code) && x.MergedIntoId == null && x.IsActive && x.MinimumAge == 0,
            x => x.Id, new Pagination { PageSize = 2 }, ct);
        if (matches.TotalCount > 1) throw PosException.Conflict("Barcode and SKU resolve to different existing products; review the catalog codes.");
        if (matches.TotalCount == 0) throw PosException.Missing();
        var view = await ProductViewAsync(matches.Items[0], ct);
        // The register always sells at the store's effective price, so lookup carries the override when one exists.
        var storePrices = await StorePricesAsync(store.Id, [view.Id], ct);
        return ResponseMessage.Ok(storePrices.TryGetValue(view.Id, out var storePrice) ? view with { StorePriceCents = storePrice.PriceCents } : view);
    }

    public Task<ResponseMessage> CreateProductAsync(ProductInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Product.Create", key, model, async () =>
    {
        Location store;
        if (request.Role == UserRole.Cashier)
        {
            var actor = await ActorAsync(ct);
            if (actor.Locations.Count != 1 || actor.Locations.Single().LocationId != model.StoreId || actor.Registers.Count == 0 || string.IsNullOrWhiteSpace(model.Barcode)) throw PosException.Forbidden();
            if (!model.RegisterId.HasValue) throw PosException.Invalid("Register id is required for cashier quick-add.");
            store = (await CashierRegisterAsync(model.RegisterId.Value, ct)).Store;
        }
        else store = await AdministrativeStoreAsync(model.StoreId, ct);
        var organizationId = store.OrganizationId;
        if (model.InitialPriceCents.HasValue && (model.InitialPriceCents < 0 || model.InitialPriceCents > 10_000_000_000L || model.InitialPriceCurrency is not ("PKR" or "USD" or "EUR" or "GBP" or "AED" or "CAD" or "AUD")))
            throw PosException.Invalid("Provide a valid initial price and supported currency.");
        if (!model.InitialPriceCents.HasValue && model.InitialPriceCurrency != null) throw PosException.Invalid("Initial price is required with its currency.");

        if (model.RegisterId.HasValue && !await Repository.AnyAsync<Register>(x => x.Id == model.RegisterId && x.LocationId == store.Id, ct))
            throw PosException.Invalid("Register must belong to the target store.");
        if (model.ConfirmedSimilarIds.Length != 0)
        {
            var confirmed = await Repository.PageAsync<Product, Guid>(x => x.OrganizationId == organizationId && model.ConfirmedSimilarIds.Contains(x.Id),
                x => x.Id, new Pagination { PageSize = 100 }, ct);
            if (confirmed.TotalCount != model.ConfirmedSimilarIds.Distinct().Count()) throw PosException.Invalid("Confirmed products must belong to the target organization.");
        }
        if (await Repository.AnyAsync<Product>(x => x.OrganizationId == organizationId && x.NormalizedName == null, ct)) throw PosException.Conflict("The organization catalog requires name normalization before new products can be added.");
        var name = model.Name.Trim();
        var normalized = NormalizeName(name);
        var sku = model.Sku.Trim().ToUpperInvariant();
        var barcode = string.IsNullOrWhiteSpace(model.Barcode) ? null : model.Barcode.Trim().ToUpperInvariant();
        if (normalized.Length == 0 || sku.Length == 0 || string.IsNullOrWhiteSpace(model.Category)) throw PosException.Invalid("Name, SKU and category are required.");
        if (await Repository.AnyAsync(ExactProductMatch(organizationId, normalized, sku, barcode), ct))
            throw PosException.Conflict("A product with the same SKU, barcode or normalized name already exists.");
        var similar = await Repository.PageAsync(SimilarProductMatch(organizationId, name, normalized, model.ConfirmedSimilarIds),
            x => (object)new { x.Id, x.Name, x.Sku }, new Pagination { PageSize = 100 }, ct);
        if (similar.TotalCount > 0) throw new ProductConflictException(similar);
        var categoryName = model.Category.Trim();
        var category = await Repository.FindAsync<Category>(x => x.OrganizationId == organizationId && x.Name == categoryName, ct);
        if (category == null) { category = new Category { OrganizationId = organizationId, Name = categoryName }; Repository.Add(category); }
        var product = new Product { OrganizationId = organizationId, SubmittedAtLocationId = model.StoreId, CategoryId = category.Id, Name = name, NormalizedName = normalized,
            Sku = sku, Barcode = barcode, Description = model.Description.Trim(), PriceCents = model.InitialPriceCents, Currency = model.InitialPriceCurrency, IsTaxable = false, MinimumAge = 0, PendingReview = request.Role == UserRole.Cashier };
        Repository.Add(product);
        AuditOrganization(organizationId, "Alpha.Product.CreatedPending", product.Id, model.StoreId);
        return MapProduct(product, category.Name);
    }, ct);

    public Task<ResponseMessage> DeleteProductAsync(Guid id, string key, CancellationToken ct) => MutateAsync("Alpha.Product.Delete", key, new { id }, async () =>
    {
        var product = await Repository.FindAsync<Product>(x => x.Id == id && (Platform || x.OrganizationId == OrgId), ct) ?? throw PosException.Missing();
        if (!Platform && !OrganizationAdmin && (request.Role != UserRole.Manager || !product.SubmittedAtLocationId.HasValue)) throw PosException.Forbidden();
        await OrganizationScopeAsync(product.OrganizationId, ct);
        if (product.SubmittedAtLocationId.HasValue) await StoreScopeAsync(product.OrganizationId, product.SubmittedAtLocationId.Value, true, ct);
        if (product.SyncedOn.HasValue) throw PosException.Conflict("Only Pending products can be deleted.");
        if (await Repository.HasDependenciesAsync("product", id, ct)) throw PosException.Conflict("Product has dependent records and cannot be deleted.");
        Repository.Remove(product);
        AuditOrganization(product.OrganizationId, "Alpha.Product.Deleted", id, product.SubmittedAtLocationId);
        return null;
    }, ct);

    private static ProductView MapProduct(Product x, string category) => new(x.Id, x.OrganizationId, x.SubmittedAtLocationId, x.Name, x.Sku, x.Barcode, category, x.Description, x.SyncedOn.HasValue ? "synced" : "pending", x.CreatedOn, x.PendingReview ? "pending" : x.ReviewedOn.HasValue && x.ReviewedBy.HasValue ? (x.IsActive ? "approved" : "rejected") : "not-required",
        x.PriceCents, x.Currency, x.Revision, x.IsActive);
}
