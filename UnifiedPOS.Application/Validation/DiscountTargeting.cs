using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Application.Validation;

// Configuration membership only. This does not evaluate a cart or allocate a saving.
public static class DiscountTargeting
{
    public static bool Includes(Target target, Guid productId, Guid categoryId, IReadOnlySet<Guid> globalExclusions) =>
        !globalExclusions.Contains(productId) && !target.ExcludedProductIds.Contains(productId) && !target.ExcludedCategoryIds.Contains(categoryId) &&
        (target.Mode == "all" || (target.Mode == "products" && target.ProductIds.Contains(productId)) || (target.Mode == "categories" && target.CategoryIds.Contains(categoryId)));

    public static List<DiscountReference> References(Guid organizationId, ConfigurationInput configuration)
    {
        var result = new List<DiscountReference>();
        void Add(Target target, string prefix)
        {
            result.AddRange(target.CategoryIds.Select(id => new DiscountReference { OrganizationId = organizationId, Kind = prefix + "-category", CategoryId = id }));
            result.AddRange(target.ProductIds.Select(id => new DiscountReference { OrganizationId = organizationId, Kind = prefix + "-product", ProductId = id }));
            result.AddRange(target.ExcludedCategoryIds.Select(id => new DiscountReference { OrganizationId = organizationId, Kind = prefix + "-excluded-category", CategoryId = id }));
            result.AddRange(target.ExcludedProductIds.Select(id => new DiscountReference { OrganizationId = organizationId, Kind = prefix + "-excluded-product", ProductId = id }));
        }
        Add(configuration.Qualifying, "qualifying");
        if (configuration.Reward is { } reward) Add(reward, "reward");
        result.AddRange(configuration.Availability.StoreIds.Select(id => new DiscountReference { OrganizationId = organizationId, Kind = "store", StoreId = id }));
        return result;
    }
    public static Dictionary<string, string[]> ReferenceErrors(ConfigurationInput configuration, ReferenceCatalog catalog, IReadOnlySet<Guid> globalExclusions)
    {
        var errors = new Dictionary<string, string[]>();
        var products = catalog.Products.ToDictionary(x => x.Id);
        void TargetErrors(Target target, string path)
        {
            if (target.CategoryIds.Except(catalog.CategoryIds).Any()) errors[path + ".categoryIds"] = ["Categories must exist in the target organization."];
            if (target.ExcludedCategoryIds.Except(catalog.CategoryIds).Any()) errors[path + ".excludedCategoryIds"] = ["Excluded categories must exist in the target organization."];
            if (target.ProductIds.Any(id => !products.ContainsKey(id))) errors[path + ".productIds"] = ["Products must exist in the target organization."];
            if (target.ExcludedProductIds.Any(id => !products.ContainsKey(id))) errors[path + ".excludedProductIds"] = ["Excluded products must exist in the target organization."];
            if (target.ProductIds.Any(id => products.TryGetValue(id, out var product) && !product.Available)) errors[path + ".productIds"] = ["Selected products must be active, unmerged general-retail products."];
            if (target.Mode == "products" && target.ProductIds.Length > 0 && !target.ProductIds.Any(id => products.TryGetValue(id, out var product) && product.Available && Includes(target, id, product.CategoryId, globalExclusions)))
                errors[path] = ["All selected products are unavailable or excluded by category, product or organization policy."];
        }
        TargetErrors(configuration.Qualifying, "qualifying");
        if (configuration.Reward is { } reward) TargetErrors(reward, "reward");
        if (configuration.Availability.StoreIds.Except(catalog.StoreIds).Any()) errors["availability.storeIds"] = ["Stores must be active and belong to the target organization."];
        return errors;
    }
}
