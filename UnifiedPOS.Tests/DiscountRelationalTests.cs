using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Infrastructure;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [SqlServerFact]
    public async Task RelationalDiscountMigrationConcurrencyReferencesAndOrganizationPurge()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
        { InitialCatalog = "UnifiedPOS_DiscountTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        try
        {
            using var f = await Fixture.Create(options);
            var platform = await f.AddActor(UserRole.PlatformAdmin, true);
            var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
            var input = BasicDiscount(); input.Qualifying = new() { Mode = "products", ProductIds = [f.Product.Id] };
            var created = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, input, 0, Key(), default));
            async Task<int> Edit(string name)
            {
                await using var context = new POSContext(options);
                var instance = new AlphaService(new UnitOfWork(context), new ActorContext(platform.User, platform.Session), new PasswordHasher<User>());
                try { await instance.SaveDiscountAsync(org, created.Id, BasicDiscount(name), 1, Key(), default); return 200; }
                catch (PosException error) when (error.StatusCode == 409) { return 409; }
                catch (DbUpdateConcurrencyException) { return 409; }
            }
            var outcomes = await Task.WhenAll(Edit("First"), Edit("Second"));
            Assert.Equal(new[] { 200, 409 }, outcomes.Order());
            f.Context.ChangeTracker.Clear();
            var row = await f.Context.Set<DiscountConfiguration>().AsNoTracking().SingleAsync(x => x.Id == created.Id);
            Assert.Equal(2, row.Revision);
            Assert.Equal(2, await f.Context.Set<DiscountConfigurationVersion>().CountAsync(x => x.DiscountId == created.Id));

            // Database composite FKs reject cross-tenant references independently of service validation.
            var foreignCategory = new Category { OrganizationId = platform.User.OrganizationId, Name = "Foreign" };
            var foreignProduct = new Product { OrganizationId = platform.User.OrganizationId, CategoryId = foreignCategory.Id, Name = "Foreign", Sku = "FOREIGN" };
            f.Context.AddRange(foreignCategory, foreignProduct); await f.Context.SaveChangesAsync();
            f.Context.Add(new DiscountReference { OrganizationId = org, DiscountId = created.Id, Kind = "qualifying-product", ProductId = foreignProduct.Id });
            await Assert.ThrowsAsync<DbUpdateException>(() => f.Context.SaveChangesAsync()); f.Context.ChangeTracker.Clear();
            await service.SaveDiscountPolicyAsync(org, new() { ProductIds = [f.Product.Id] }, Key(), default);
            f.Context.ChangeTracker.Clear();
            f.Context.Remove(await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id));
            await Assert.ThrowsAsync<DbUpdateException>(() => f.Context.SaveChangesAsync()); f.Context.ChangeTracker.Clear();
            var version = await f.Context.Set<DiscountConfigurationVersion>().FirstAsync(); version.State = "archived";
            await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync()); f.Context.ChangeTracker.Clear();

            // Full tenant deletion already has an explicit historical purge contract; new dependencies join it atomically.
            await service.SaveDiscountAsync(platform.User.OrganizationId, null, BasicDiscount("Survives"), 0, Key(), default);
            await service.DeleteRecordAsync("organization", org, Key(), default);
            Assert.False(await f.Context.Set<DiscountReference>().AnyAsync(x => x.OrganizationId == org));
            Assert.False(await f.Context.Set<DiscountConfigurationVersion>().AnyAsync(x => x.OrganizationId == org));
            Assert.False(await f.Context.Set<DiscountExclusionPolicyVersion>().AnyAsync(x => x.OrganizationId == org));
            Assert.False(await f.Context.Set<DiscountExclusionPolicy>().AnyAsync(x => x.OrganizationId == org));
            Assert.Single(await f.Context.Set<DiscountConfiguration>().ToListAsync());
        }
        finally
        {
            await using var cleanup = new POSContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
