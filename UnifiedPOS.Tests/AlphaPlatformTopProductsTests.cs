using System.Text;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Fact]
    public async Task PlatformTopProductsPagesPerStoreAndFiltersCurrency()
    {
        using var f = await Fixture.Create();
        await AssertPlatformTopProductsAsync(f);
    }

    // InMemory evaluates any LINQ; only SQL Server proves the grouped query translates.
    [SqlServerFact]
    public async Task SqlServerPlatformTopProductsAndCustomersTranslate()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
        { InitialCatalog = "UnifiedPOS_AlphaTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        await using var cleanup = new POSContext(options);
        try
        {
            using var f = await Fixture.Create(options);
            await AssertPlatformTopProductsAsync(f);
        }
        finally { await cleanup.Database.EnsureDeletedAsync(); }
    }

    private static async Task AssertPlatformTopProductsAsync(Fixture f)
    {
        var day = DateTime.UtcNow.Date;
        var (otherStore, otherRegister) = await AddKarachiStoreAsync(f);
        await SeedCompletedSaleAsync(f, day.AddHours(1), 300, quantity: 3);
        await SeedCompletedSaleAsync(f, day.AddHours(2), 100, otherStore.Id, otherRegister.Id, quantity: 1);
        await SeedCompletedSaleAsync(f, day.AddHours(3), 900, currency: "USD", quantity: 2);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        PlatformReportQuery Query(string? currency) => new() { OrganizationId = f.Actor.OrganizationId, Currency = currency, From = day, To = day.AddDays(1) };

        var first = Assert.IsType<PlatformTopProductsView>((await service.PlatformTopProductsAsync(Query("PKR"), new() { CurrentPage = 1, PageSize = 1 }, default)).data);
        var second = Assert.IsType<PlatformTopProductsView>((await service.PlatformTopProductsAsync(Query("PKR"), new() { CurrentPage = 2, PageSize = 1 }, default)).data);
        Assert.Equal((2, 2), (first.Rows.TotalCount, second.Rows.TotalCount));
        var top = Assert.Single(first.Rows.Items);
        var next = Assert.Single(second.Rows.Items);
        Assert.Equal((f.Store.Id, f.Product.Id, "Coffee", "COFFEE", "PKR", 3L, 300L), (top.StoreId, top.ProductId, top.Name, top.Sku, top.Currency, top.Quantity, top.AmountCents));
        Assert.Equal((otherStore.Id, f.Product.Id, 1L, 100L), (next.StoreId, next.ProductId, next.Quantity, next.AmountCents));

        var all = Assert.IsType<PlatformTopProductsView>((await service.PlatformTopProductsAsync(Query(null), new(), default)).data);
        Assert.Equal(["USD", "PKR", "PKR"], all.Rows.Items.Select(x => x.Currency));

        var csv = Encoding.UTF8.GetString((await service.ExportPlatformTopProductsAsync(Query("PKR"), default)).Content);
        Assert.StartsWith("organizationId,storeId,productId,name,sku,currency,quantity,amountCents", csv);
        Assert.Equal(3, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);

        var customers = Assert.IsType<PlatformCustomerReportView>((await service.PlatformCustomerReportAsync(Query(null), new() { CurrentPage = 2, PageSize = 1 }, default)).data);
        Assert.Equal(0, customers.TopCustomers.TotalCount);
        await AssertStatus(403, () => f.Service.PlatformTopProductsAsync(Query(null), new(), default));
    }
}
