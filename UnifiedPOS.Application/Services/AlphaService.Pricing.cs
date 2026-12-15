using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string CatalogPriceSource = "catalog";
    public const string OverridePriceSource = "override";
    private const int MaximumCartLines = 100;

    private sealed record PricedLine(Product Product, int Quantity, long UnitPriceCents, long? ServerPriceCents, string PriceSource, string? PriceOverrideReason);
    private sealed record StorePrice(Guid ProductId, long PriceCents, string Currency);

    public Task<ResponseMessage> UpdateProductAsync(Guid id, ProductUpdateInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Product.Update", key, new { id, model }, async () =>
    {
        var product = await Repository.FindAsync<Product>(x => x.Id == id && x.MergedIntoId == null && x.MinimumAge == 0, ct) ?? throw PosException.Missing();
        await ProductEditScopeAsync(product, ct);
        if (product.Revision != model.ExpectedRevision) throw PosException.Conflict("Product revision is stale. Reload the product before saving.");
        var organization = await Repository.FindAsync<Organization>(x => x.Id == product.OrganizationId, ct) ?? throw PosException.Missing();
        if (model.Currency != organization.Currency) throw PosException.Invalid("Product prices use the organization currency.");

        var name = model.Name.Trim();
        var categoryName = model.Category.Trim();
        var description = model.Description.Trim();
        var normalized = NormalizeName(name);
        if (normalized.Length == 0 || categoryName.Length == 0) throw PosException.Invalid("Name and category are required.");

        var currentCategory = await Repository.FindAsync<Category>(x => x.Id == product.CategoryId && x.OrganizationId == product.OrganizationId, ct);
        // Thrive owns the descriptive metadata of synchronized products; only local price and availability are editable.
        if (product.SyncedOn.HasValue && (name != product.Name || description != product.Description || categoryName != currentCategory?.Name))
            throw PosException.Conflict("Synced products keep Thrive-owned name, category and description; only price and availability can change.");
        if (normalized != product.NormalizedName && await Repository.AnyAsync<Product>(x => x.OrganizationId == product.OrganizationId && x.Id != id && x.NormalizedName == normalized, ct))
            throw PosException.Conflict("A product with the same normalized name already exists.");

        var category = currentCategory?.Name == categoryName ? currentCategory
            : await Repository.FindAsync<Category>(x => x.OrganizationId == product.OrganizationId && x.Name == categoryName, ct);
        if (category == null) { category = new Category { OrganizationId = product.OrganizationId, Name = categoryName }; Repository.Add(category); }

        var priceChanged = product.PriceCents != model.PriceCents || product.Currency != model.Currency;
        if (model.ClearCost && model.CostCents.HasValue) throw PosException.Invalid("Send either costCents or clearCost, not both.");
        var cost = model.ClearCost ? null : model.CostCents ?? product.CostCents;
        if (cost != product.CostCents)
        {
            if (!OrganizationAdmin) throw PosException.Forbidden();
            product.CostCents = cost;
            AuditOrganization(product.OrganizationId, "Alpha.Product.CostChanged", id, product.SubmittedAtLocationId);
        }
        product.Name = name;
        product.Description = description;
        product.CategoryId = category.Id;
        product.PriceCents = model.PriceCents;
        product.Currency = model.Currency;
        product.IsActive = model.IsActive;
        product.Revision++;
        product.ModifiedOn = DateTime.UtcNow;
        AuditOrganization(product.OrganizationId, priceChanged ? "Alpha.Product.UpdatedWithPrice" : "Alpha.Product.Updated", id, product.SubmittedAtLocationId);
        return WithCost(MapProduct(product, category.Name), product);
    }, ct);

    public async Task<ResponseMessage> StoreProductPriceAsync(Guid storeId, Guid productId, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        var product = await PricedProductAsync(store.OrganizationId, productId, ct);
        var price = await Repository.FindAsync<StoreProductPrice>(x => x.StoreId == storeId && x.ProductId == productId, ct);
        return ResponseMessage.Ok(MapStorePrice(store, product, price));
    }

    public Task<ResponseMessage> SaveStoreProductPriceAsync(Guid storeId, Guid productId, StoreProductPriceInput model, string key, CancellationToken ct) => MutateAsync("Alpha.StorePrice.Save", key, new { storeId, productId, model }, async () =>
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, true, ct);
        if (request.Role is not (UserRole.PlatformAdmin or UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        var product = await PricedProductAsync(store.OrganizationId, productId, ct);
        var organization = await Repository.FindAsync<Organization>(x => x.Id == store.OrganizationId, ct) ?? throw PosException.Missing();
        if (model.Currency != organization.Currency) throw PosException.Invalid("Store prices use the organization currency.");

        var price = await Repository.FindAsync<StoreProductPrice>(x => x.StoreId == storeId && x.ProductId == productId, ct);
        if ((price?.Revision ?? 0) != model.ExpectedRevision) throw PosException.Conflict("Store price revision is stale. Reload before saving.");
        if (price == null)
        {
            price = new StoreProductPrice { OrganizationId = store.OrganizationId, StoreId = storeId, ProductId = productId };
            Repository.Add(price);
        }
        else price.Revision++;
        price.PriceCents = model.PriceCents;
        price.Currency = model.Currency;
        price.ModifiedOn = DateTime.UtcNow;
        AuditOrganization(store.OrganizationId, model.PriceCents.HasValue ? "Alpha.StorePrice.Saved" : "Alpha.StorePrice.Cleared", productId, storeId);
        return MapStorePrice(store, product, price);
    }, ct);

    private async Task ProductEditScopeAsync(Product product, CancellationToken ct)
    {
        await OrganizationScopeAsync(product.OrganizationId, ct);
        if (Platform || OrganizationAdmin) return;
        // Store administrators may only correct Pending products that originated in their selected store.
        if (request.Role != UserRole.Manager || product.SyncedOn.HasValue || product.SubmittedAtLocationId is not Guid originStoreId) throw PosException.Forbidden();
        await StoreScopeAsync(product.OrganizationId, originStoreId, true, ct);
    }

    private async Task<Product> PricedProductAsync(Guid organizationId, Guid productId, CancellationToken ct) =>
        await Repository.FindAsync<Product>(x => x.Id == productId && x.OrganizationId == organizationId && x.MergedIntoId == null && x.MinimumAge == 0, ct)
        ?? throw PosException.Missing();

    private static StoreProductPriceView MapStorePrice(Location store, Product product, StoreProductPrice? price) =>
        new(store.Id, product.Id, price?.Currency ?? product.Currency ?? "", product.PriceCents, price?.PriceCents, price?.PriceCents ?? product.PriceCents, price?.Revision ?? 0);

    private async Task<Dictionary<Guid, StorePrice>> StorePricesAsync(Guid storeId, Guid[] productIds, CancellationToken ct) =>
        (await Repository.PageAsync<StoreProductPrice, StorePrice>(x => x.StoreId == storeId && productIds.Contains(x.ProductId) && x.PriceCents != null,
            x => new StorePrice(x.ProductId, x.PriceCents!.Value, x.Currency), new Pagination { PageSize = MaximumCartLines }, ct)).Items.ToDictionary(x => x.ProductId);

    // Resolves each line against the server price (store override, else catalog). An entered price that differs is a flagged override.
    private async Task<PricedLine[]> PriceLinesAsync(QuoteInput model, Location store, CancellationToken ct)
    {
        ValidateLines(model);
        var products = await QuoteProductsAsync(model, ct);
        var storePrices = await StorePricesAsync(store.Id, products.Select(x => x.Id).ToArray(), ct);
        return model.Lines.Select(input =>
        {
            var product = products.Single(x => x.Id == input.ProductId);
            long? serverPrice = product.PriceCents;
            var serverCurrency = product.Currency;
            if (storePrices.TryGetValue(product.Id, out var storePrice)) { serverPrice = storePrice.PriceCents; serverCurrency = storePrice.Currency; }
            if (serverPrice.HasValue && serverCurrency != model.Currency)
                throw PosException.Invalid($"Product {product.Sku} is priced in {serverCurrency}; amounts are never mixed across currencies.");
            if (!input.UnitPriceCents.HasValue || input.UnitPriceCents == serverPrice)
            {
                if (!serverPrice.HasValue) throw PosException.Invalid($"Product {product.Sku} has no price. Enter a price with an override reason.");
                return new PricedLine(product, input.Quantity, serverPrice.Value, serverPrice, CatalogPriceSource, null);
            }
            var reason = input.PriceOverrideReason?.Trim();
            if (string.IsNullOrEmpty(reason)) throw PosException.Invalid($"A reason is required to override the price of {product.Sku}.");
            return new PricedLine(product, input.Quantity, input.UnitPriceCents.Value, serverPrice, OverridePriceSource, reason);
        }).ToArray();
    }
}
