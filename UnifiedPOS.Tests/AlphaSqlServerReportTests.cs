using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    // Report, summary and directory queries are LINQ the in-memory provider accepts even when SQL Server cannot translate it.
    [SqlServerFact]
    public async Task SqlServerTranslatesEveryReportAndDashboardQuery()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
        { InitialCatalog = "UnifiedPOS_AlphaTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        await using var cleanup = new POSContext(options);
        try
        {
            using var f = await Fixture.Create(options);
            var org = f.Actor.OrganizationId;
            await CompleteCashSaleAsync(f);
            var owner = await f.AddActor(UserRole.Owner);
            var admin = f.For(owner.User, owner.Session);
            var manager = await SelectedManagerAsync(f);
            await manager.AdjustStockAsync(f.Store.Id, new() { ProductId = f.Product.Id, QuantityDelta = 5, Reason = "received" }, Key(), default);
            await f.Service.HeartbeatAsync(f.Register.Id, default);

            var sale = await CompleteCashSaleAsync(f);
            var lineId = (await f.Context.Set<UnifiedPOS.Domain.Entities.CheckoutDraftLine>().FirstAsync(x => x.CheckoutDraftId == sale.Id)).Id;
            await manager.RefundSaleAsync(sale.Id, new() { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Damaged" }, Key(), default);
            Assert.IsType<UnifiedPOS.Application.DTOs.OperationsDTO.SaleRefundsView>((await manager.SaleRefundsAsync(sale.Id, default)).data);
            Assert.IsType<StoreSummaryView>((await admin.StoreSummaryAsync(f.Store.Id, default)).data);
            Assert.IsType<CatalogSummaryView>((await admin.CatalogSummaryAsync(org, null, default)).data);
            Assert.IsType<CatalogSummaryView>((await admin.CatalogSummaryAsync(org, f.Store.Id, default)).data);
            foreach (var group in new[] { "day", "hour", "store", "register", "cashier", "category" })
                Assert.IsType<SalesReportView>((await admin.SalesReportAsync(org, Today(group), default)).data);
            Assert.IsType<TopProductsView>((await admin.TopProductsAsync(org, Today(), default)).data);
            Assert.NotEmpty((await admin.ExportSalesReportAsync(org, Today("store"), default)).Content);
            Assert.IsType<DataListResponse<StockView>>((await admin.StockAsync(f.Store.Id, new() { LowStockOnly = true }, new() { SearchString = "co" }, default)).data);
            Assert.IsType<DataListResponse<StockMovementView>>((await manager.StockMovementsAsync(f.Store.Id, new(), new(), default)).data);
            Assert.IsType<DataListResponse<AuditEventView>>((await admin.AuditEventsAsync(org, new() { Action = "Alpha" }, new(), default)).data);
            Assert.IsType<DuplicateCheckView>((await admin.ProductDuplicatesAsync(org, new() { Name = "Coffee", Sku = "X" }, default)).data);
            await admin.CreateCustomerAsync(org, new() { Name = "Ana", Phone = "+1 555-0100" }, Key(), default);
            Assert.Single(Assert.IsType<DataListResponse<CustomerView>>((await admin.CustomersAsync(org, new() { SearchString = "555" }, default)).data).Items);
            Assert.IsType<DataListResponse<RegisterView>>((await admin.RegistersAsync(org, f.Store.Id, new(), default)).data);
            var range = new DashboardQuery { From = DateTime.UtcNow.AddDays(-1), To = DateTime.UtcNow.AddHours(1) };
            Assert.IsType<DiscountReportView>((await admin.DiscountReportAsync(org, range, default)).data);
            Assert.Equal(2, Assert.IsType<CustomerReportView>((await manager.CustomerReportAsync(org, range, default)).data).AnonymousSalesCount);
            foreach (var period in new[] { "today", "week", "month", "year" })
                Assert.IsType<OverviewView>((await admin.OverviewAsync(org, new() { Period = period }, default)).data);
            var month = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            await admin.SaveTargetAsync(org, new() { Period = "month", PeriodStart = month, StoreId = f.Store.Id, Currency = "PKR", TargetCents = 1000 }, Key(), default);
            Assert.Single(Assert.IsType<TargetView[]>((await manager.TargetsAsync(org, new(), default)).data));
            Assert.Equal(1000, Assert.IsType<TargetProgressView>((await manager.TargetProgressAsync(org, new() { Period = "month" }, default)).data).TargetCents);
            var exceptions = Assert.IsType<ExceptionItem[]>((await admin.ExceptionsAsync(org, new(), default)).data);
            Assert.Contains(exceptions, x => x.Kind == "refund"); Assert.Contains(exceptions, x => x.Kind == "stock-adjustment");
            Assert.IsType<StoreHealthView>((await manager.StoreHealthAsync(f.Store.Id, default)).data);
            Assert.IsType<ManualDiscountOption[]>((await f.Service.ManualDiscountsAsync(f.Register.Id, default)).data);
            var platform = await f.AddActor(UserRole.PlatformAdmin, true);
            Assert.NotNull((await f.For(platform.User, platform.Session).PlatformSummaryAsync(new(), default)).data);
        }
        finally { await cleanup.Database.EnsureDeletedAsync(); }
    }
}
