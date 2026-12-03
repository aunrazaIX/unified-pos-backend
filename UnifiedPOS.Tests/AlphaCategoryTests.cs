using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Theory]
    [InlineData(UserRole.PlatformAdmin)]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Cashier)]
    public async Task CategoriesFollowCatalogRoleScope(UserRole role)
    {
        using var f = await Fixture.Create();
        var actor = await f.AddActor(role, role == UserRole.PlatformAdmin);
        var service = f.For(actor.User, actor.Session);
        if (role == UserRole.Manager)
        {
            await AssertStatus(403, () => service.CategoriesAsync(f.Actor.OrganizationId, new(), default));
            await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        }
        var response = await service.CategoriesAsync(f.Actor.OrganizationId, new(), default);
        Assert.Equal("General", Assert.Single(Assert.IsType<DataListResponse<CategoryView>>(response.data).Items).Name);
        if (role != UserRole.PlatformAdmin)
        {
            var foreign = await f.AddActor(UserRole.Owner, true);
            await AssertStatus(403, () => service.CategoriesAsync(foreign.User.OrganizationId, new(), default));
        }
        else
            await AssertStatus(404, () => service.CategoriesAsync(Guid.NewGuid(), new(), default));
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Cashier)]
    public async Task CategoriesRejectInactiveStoreAndRemovedAssignments(UserRole role)
    {
        using var f = await Fixture.Create();
        var actor = await f.AddActor(role);
        var service = f.For(actor.User, actor.Session);
        if (role == UserRole.Manager) await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        var store = await f.Context.Set<Location>().SingleAsync();
        store.IsActive = false;
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        await AssertStatus(403, () => service.CategoriesAsync(f.Actor.OrganizationId, new(), default));
        store = await f.Context.Set<Location>().SingleAsync(); store.IsActive = true;
        f.Context.RemoveRange(await f.Context.Set<UserLocation>().Where(x => x.UserId == actor.User.Id).ToListAsync());
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        await AssertStatus(403, () => service.CategoriesAsync(f.Actor.OrganizationId, new(), default));
    }

    [Fact]
    public async Task CategoriesSearchPageAndOrderUnusedCategoriesWithoutTenantLeakageOrWrites()
    {
        using var f = await Fixture.Create();
        var foreign = await f.AddActor(UserRole.Owner, true);
        var org = f.Actor.OrganizationId;
        f.Context.AddRange(new Category { OrganizationId = org, Name = "zebra" },
            new Category { OrganizationId = org, Name = "apple" },
            new Category { OrganizationId = org, Name = "Apricot" },
            new Category { OrganizationId = foreign.User.OrganizationId, Name = "apple foreign" });
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        async Task<DataListResponse<CategoryView>> Read(Pagination page) => Assert.IsType<DataListResponse<CategoryView>>(
            (await f.Service.CategoriesAsync(org, page, default)).data);
        var first = await Read(new() { PageSize = 2 });
        Assert.Equal(4, first.TotalCount);
        Assert.Equal(new[] { "apple", "Apricot" }, first.Items.Select(x => x.Name));
        Assert.Equal(first.Items, (await Read(new() { PageSize = 2 })).Items);
        var second = await Read(new() { CurrentPage = 2, PageSize = 2 });
        Assert.Equal(new[] { "General", "zebra" }, second.Items.Select(x => x.Name));
        Assert.Equal(2, second.CurrentPage); Assert.Equal(2, second.PageSize);
        var search = await Read(new() { SearchString = "AP" });
        Assert.Equal(2, search.TotalCount);
        Assert.Equal(first.Items, search.Items);
        Assert.Empty((await Read(new() { SearchString = "missing" })).Items);
        Assert.Empty((await Read(new() { CurrentPage = 3, PageSize = 2 })).Items);
        Assert.Equal(4, (await Read(new() { SearchString = "" })).TotalCount);
        Assert.DoesNotContain(f.Context.ChangeTracker.Entries(), x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
        Assert.Equal(5, await f.Context.Set<Category>().CountAsync());
    }

    [Fact]
    public async Task CategoriesUseIdToBreakEqualNameTies()
    {
        using var f = await Fixture.Create();
        var categories = new[] {
            new Category { OrganizationId = f.Actor.OrganizationId, Name = "Same" },
            new Category { OrganizationId = f.Actor.OrganizationId, Name = "Same" }
        };
        // InMemory permits historical duplicate names so the final ordering key is exercised.
        f.Context.AddRange(categories); await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var ids = new List<Guid>();
        for (var page = 1; page <= 2; page++)
        {
            var result = await f.Service.CategoriesAsync(f.Actor.OrganizationId,
                new() { SearchString = "same", CurrentPage = page, PageSize = 1 }, default);
            ids.Add(Assert.Single(Assert.IsType<DataListResponse<CategoryView>>(result.data).Items).Id);
        }
        Assert.Equal(categories.Select(x => x.Id).OrderBy(x => x), ids);
        Assert.Empty(f.Context.ChangeTracker.Entries<Category>());
    }

    [Theory]
    [InlineData(0, 25, null)]
    [InlineData(1000001, 25, null)]
    [InlineData(1, 0, null)]
    [InlineData(1, 101, null)]
    [InlineData(1, 25, "long")]
    public void CategoryDirectoryUsesStandardPaginationValidation(int currentPage, int pageSize, string? search)
    {
        var page = new Pagination { CurrentPage = currentPage, PageSize = pageSize, SearchString = search == null ? null : new string('x', 101) };
        Assert.False(Validator.TryValidateObject(page, new ValidationContext(page), [], true));
    }
}
