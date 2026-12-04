using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using UnifiedPOS.API.Controllers;
using Xunit;

namespace UnifiedPOS.Tests;

public class SupportedAlphaContractTests
{
    // Audited frontend proxy operations, dedicated auth calls and the required category API.
    // Update only after reviewing the frontend and all five personas.
    public static TheoryData<string> SupportedOperations => new()
    {
        "GET /api/v1/alpha/organizations/{organizationId}/discounts",
        "POST /api/v1/alpha/organizations/{organizationId}/discounts",
        "GET /api/v1/alpha/organizations/{organizationId}/discounts/{id}",
        "PUT /api/v1/alpha/organizations/{organizationId}/discounts/{id}",
        "POST /api/v1/alpha/organizations/{organizationId}/discounts/{id}/lifecycle",
        "GET /api/v1/alpha/organizations/{organizationId}/discounts/{id}/versions",
        "GET /api/v1/alpha/organizations/{organizationId}/discount-product-exclusions",
        "PUT /api/v1/alpha/organizations/{organizationId}/discount-product-exclusions",
        "GET /api/v1/alpha/organizations/{organizationId}/discount-product-exclusions/versions",
        "POST /api/v1/alpha/organizations/{organizationId}/stores/{storeId}/location-images",
        "DELETE /api/v1/alpha/organizations/{organizationId}/stores/{storeId}/location-images/{imageId}",
        "PUT /api/v1/alpha/organizations/{organizationId}/stores/{storeId}/google-maps",
        "GET /api/v1/alpha/stores/{storeId}/location-images/{imageId}",
        "PUT /api/v1/alpha/stores/{storeId}/registers/{registerId}/cashiers",
        "GET /api/v1/alpha/records/{kind}/{id}",
        "DELETE /api/v1/alpha/records/{kind}/{id}",
        "GET /api/v1/alpha/organizations/{organizationId}/inspection/{kind}",
        "GET /api/v1/alpha/context",
        "POST /api/v1/alpha/selected-store",
        "GET /api/v1/alpha/organizations",
        "POST /api/v1/alpha/organizations",
        "PUT /api/v1/alpha/organizations/{id}",
        "GET /api/v1/alpha/organizations/{organizationId}/stores",
        "POST /api/v1/alpha/organizations/{organizationId}/stores",
        "PUT /api/v1/alpha/organizations/{organizationId}/stores/{id}",
        "GET /api/v1/alpha/organizations/{organizationId}/stores/{storeId}/registers",
        "POST /api/v1/alpha/stores/{storeId}/registers",
        "PUT /api/v1/alpha/stores/{storeId}/registers/{id}",
        "GET /api/v1/alpha/organizations/{organizationId}/accounts",
        "POST /api/v1/alpha/organizations/{organizationId}/accounts",
        "PUT /api/v1/alpha/accounts/{id}/assignments",
        "GET /api/v1/alpha/organizations/{organizationId}/products",
        "GET /api/v1/alpha/products/{id}",
        "DELETE /api/v1/alpha/products/{id}",
        "GET /api/v1/alpha/registers/{registerId}/lookup/{code}",
        "POST /api/v1/alpha/products",
        "GET /api/v1/alpha/organizations/{organizationId}/drafts",
        "GET /api/v1/alpha/organizations/{organizationId}/completed-sales",
        "GET /api/v1/alpha/organizations/{organizationId}/activity",
        "GET /api/v1/alpha/drafts/{id}",
        "PUT /api/v1/alpha/drafts/{id}",
        "DELETE /api/v1/alpha/drafts/{id}",
        "POST /api/v1/alpha/drafts/{id}/quote",
        "POST /api/v1/alpha/drafts/{id}/complete",
        "GET /api/v1/catalog/review-queue",
        "POST /api/v1/catalog/products/{id}/review",
        "GET /api/v1/alpha/organizations/{organizationId}/categories",
        "POST /api/v1/auth/login",
        "POST /api/v1/auth/refresh",
        "POST /api/v1/auth/logout",
    };

    private static HashSet<string> ControllerOperations() => typeof(AlphaController).Assembly.GetTypes()
        .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
        .SelectMany(type => type.GetCustomAttributes<RouteAttribute>().SelectMany(route => type.GetMethods()
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>().SelectMany(attribute => attribute.HttpMethods
                .Select(verb => $"{verb} /{route.Template}/{attribute.Template}".TrimEnd('/'))))))
        .Select(operation => Regex.Replace(operation, @"\{([^}:]+):[^}]+\}", "{$1}"))
        .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> SnapshotOperations()
    {
        using var stream = typeof(SupportedAlphaContractTests).Assembly.GetManifestResourceStream("Alpha.OpenApi.json")!;
        using var document = JsonDocument.Parse(stream);
        var verbs = new HashSet<string> { "get", "post", "put", "delete", "patch" };
        return document.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject().Where(method => verbs.Contains(method.Name))
                .Select(method => $"{method.Name.ToUpperInvariant()} {path.Name}"))
            .ToHashSet(StringComparer.Ordinal);
    }

    [Theory]
    [MemberData(nameof(SupportedOperations))]
    public void SupportedFrontendAndCategoryOperationsRemainRoutedAndDocumented(string operation)
    {
        Assert.Contains(operation, ControllerOperations());
        Assert.Contains(operation, SnapshotOperations());
    }

    [Fact]
    public void DiscountOpenApiDescribesEveryBenefitAndStrictNullableNumericAndInstantInputs()
    {
        using var stream = typeof(SupportedAlphaContractTests).Assembly.GetManifestResourceStream("Alpha.OpenApi.json")!;
        using var document = JsonDocument.Parse(stream);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var mapping = schemas.GetProperty("Benefit").GetProperty("discriminator").GetProperty("mapping");
        var declared = typeof(UnifiedPOS.Application.DTOs.DiscountDTO.Benefit)
            .GetCustomAttributes<System.Text.Json.Serialization.JsonDerivedTypeAttribute>().Select(x => (string)x.TypeDiscriminator!);
        Assert.Equal(declared.Order(), mapping.EnumerateObject().Select(x => x.Name).Order());
        var amountTypes = schemas.GetProperty("Value").GetProperty("properties").GetProperty("amountMinor").GetProperty("type").EnumerateArray().Select(x => x.GetString()).ToArray();
        Assert.Contains("integer", amountTypes); Assert.DoesNotContain("string", amountTypes);
        var instant = schemas.GetProperty("Availability").GetProperty("properties").GetProperty("startsAt");
        Assert.Equal("date-time", instant.GetProperty("format").GetString());
        Assert.Contains(instant.GetProperty("type").EnumerateArray(), item => item.GetString() == "string");
    }

    [Fact]
    public void OpenApiSnapshotMatchesEveryControllerOperationAndHealth()
    {
        var runtime = ControllerOperations();
        runtime.Add("GET /health");
        Assert.Equal(runtime.Order(), SnapshotOperations().Order());
    }
}
