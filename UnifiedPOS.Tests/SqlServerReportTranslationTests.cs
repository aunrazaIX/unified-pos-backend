using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Infrastructure.Repositories;
using Xunit;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Tests;

// Runs report queries through the SQL Server provider without a server: EF translates each query to SQL before
// the interceptors suppress the connection and answer with an empty result, so untranslatable LINQ still throws.
public sealed class SqlServerReportTranslationTests
{
    private sealed class OfflineConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken ct = default) =>
            ValueTask.FromResult(InterceptionResult.Suppress());
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) => InterceptionResult.Suppress();
        public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            ValueTask.FromResult(InterceptionResult.Suppress());
    }

    private sealed class EmptyResults : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            Commands.Add(command.CommandText);
            var table = new DataTable();
            // COUNT queries read one integer; every other query gets no rows.
            if (command.CommandText.TrimStart().StartsWith("SELECT COUNT(", StringComparison.OrdinalIgnoreCase)) { table.Columns.Add("c", typeof(int)); table.Rows.Add(0); }
            return ValueTask.FromResult(InterceptionResult<DbDataReader>.SuppressWithResult(table.CreateDataReader()));
        }
    }

    private static (AlphaRepository Repository, EmptyResults Commands, POSContext Context) Offline()
    {
        var commands = new EmptyResults();
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer("Server=offline;Database=translation_only;Integrated Security=false;User Id=none;Password=none")
            .AddInterceptors(new OfflineConnection(), commands).Options;
        var context = new POSContext(options);
        return (new AlphaRepository(context), commands, context);
    }

    private static ReportScope Scope() => new(Guid.Empty, null, null, null, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow, true);

    [Fact]
    public async Task PlatformTopProductsTranslatesCountAndPage()
    {
        var (repository, commands, context) = Offline();
        await using var _ = context;
        var page = await repository.PlatformTopProductsAsync(Scope(), "PKR", new Pagination { CurrentPage = 2, PageSize = 1 }, default);
        Assert.Empty(page.Items);
        Assert.Equal(2, commands.Commands.Count);
        Assert.Contains("ORDER BY", commands.Commands[1]);
        Assert.Contains("OFFSET", commands.Commands[1]);
    }

    [Fact]
    public async Task PlatformCustomersTranslatesCountAndPage()
    {
        var (repository, commands, context) = Offline();
        await using var _ = context;
        await repository.PlatformCustomersAsync(Scope(), null, new Pagination { CurrentPage = 2, PageSize = 1 }, default);
        Assert.Equal(2, commands.Commands.Count);
        Assert.Contains("OFFSET", commands.Commands[1]);
    }

    // An inlined Guid.Empty placeholder comes back from SQL Server as nvarchar and fails to read as a Guid.
    private const string EmptyGuidLiteral = "00000000-0000-0000-0000-000000000000";

    [Theory]
    [InlineData("store")]
    [InlineData("register")]
    [InlineData("cashier")]
    [InlineData("slot")]
    [InlineData("total")]
    [InlineData("category")]
    public async Task OrganizationScopedBucketsNeverProjectEmptyGuidLiteral(string grouping)
    {
        var (repository, commands, context) = Offline();
        await using var _ = context;
        var scope = new ReportScope(Guid.NewGuid(), null, null, null, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow);
        await repository.SalesBucketsAsync(scope, grouping, default);
        await repository.RefundBucketsAsync(scope, grouping, default);
        await repository.DiscountUsageAsync(scope, default);
        Assert.NotEmpty(commands.Commands);
        Assert.All(commands.Commands, sql => Assert.DoesNotContain(EmptyGuidLiteral, sql, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PlatformExceptionsTranslatesCountAndPage()
    {
        var (repository, commands, context) = Offline();
        await using var _ = context;
        var page = await repository.PlatformExceptionsAsync(null, null, null, DateTime.UtcNow, 7, new Pagination { CurrentPage = 1, PageSize = 25 }, default);
        Assert.Empty(page.Items);
        Assert.NotEmpty(commands.Commands);
    }

    [Fact]
    public async Task OrganizationTopProductsTranslates()
    {
        var (repository, commands, context) = Offline();
        await using var _ = context;
        var organizationId = Guid.NewGuid();
        await repository.TopProductsAsync(x => x.OrganizationId == organizationId, 10, default);
        Assert.Single(commands.Commands);
    }
}
