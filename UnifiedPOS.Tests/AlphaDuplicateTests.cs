using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Fact]
    public async Task DuplicateCheckReportsExactAndSimilarProducts()
    {
        using var f = await Fixture.Create();
        var org = f.Actor.OrganizationId;
        await AssertStatus(400, () => f.Service.ProductDuplicatesAsync(org, new(), default));
        var exact = Assert.IsType<DuplicateCheckView>((await f.Service.ProductDuplicatesAsync(org, new() { Sku = f.Product.Sku.ToLowerInvariant() }, default)).data);
        Assert.True(exact.BlocksCreate);
        Assert.Equal(f.Product.Id, Assert.Single(exact.Exact).Id);
        var similar = Assert.IsType<DuplicateCheckView>((await f.Service.ProductDuplicatesAsync(org, new() { Name = f.Product.Name + " Large", Sku = "NEW-SKU" }, default)).data);
        Assert.False(similar.BlocksCreate);
        Assert.Equal(f.Product.Id, Assert.Single(similar.Similar).Id);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        Assert.IsType<DuplicateCheckView>((await f.For(platform.User, platform.Session).ProductDuplicatesAsync(org, new() { Sku = "NONE" }, default)).data);
    }
}
