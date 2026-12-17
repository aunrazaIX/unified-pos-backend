using UnifiedPOS.Application.LoyaltyProgram;
using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Infrastructure.Repositories;

namespace UnifiedPOS.Tests.Loyalty;

// The loyalty read queries run through the SQL Server provider without a server: EF translates each one to SQL
// before the interceptors suppress the connection and answer with no rows, so untranslatable LINQ still throws.
// InMemory (used by the service tests) would accept queries that SQL Server cannot run.
public sealed class LoyaltySqlServerTranslationTests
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

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            Commands.Add(command.CommandText);
            var table = new DataTable();
            var sql = command.CommandText.TrimStart();
            // Scalar queries (EXISTS, COUNT, SUM) read exactly one value; every other query gets no rows.
            if (System.Text.RegularExpressions.Regex.IsMatch(sql, @"CASE\s+WHEN\s+EXISTS"))
            {
                table.Columns.Add("c", typeof(bool));
                table.Rows.Add(false);
            }
            else if (sql.StartsWith("SELECT COUNT(", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("SELECT COALESCE(SUM(", StringComparison.OrdinalIgnoreCase)
                || sql.StartsWith("SELECT SUM(", StringComparison.OrdinalIgnoreCase))
            {
                // Sums of money (cents) and of cast values are read as long, counts and point sums as int.
                var wide = sql.Contains("bigint", StringComparison.OrdinalIgnoreCase) || sql.Contains("Cents]", StringComparison.Ordinal);
                table.Columns.Add("c", wide ? typeof(long) : typeof(int));
                table.Rows.Add(wide ? 0L : 0);
            }
            else if (sql.StartsWith("SELECT MIN(", StringComparison.OrdinalIgnoreCase) || sql.StartsWith("SELECT MAX(", StringComparison.OrdinalIgnoreCase))
            {
                table.Columns.Add("c", typeof(DateTimeOffset));
                table.Rows.Add(DBNull.Value);
            }
            return ValueTask.FromResult(InterceptionResult<DbDataReader>.SuppressWithResult(table.CreateDataReader()));
        }
    }

    private static (POSContext Context, EmptyResults Commands) Offline()
    {
        var commands = new EmptyResults();
        var options = new DbContextOptionsBuilder<POSContext>()
            .UseSqlServer("Server=offline;Database=offline;User Id=x;Password=x;TrustServerCertificate=True")
            .AddInterceptors(new OfflineConnection(), commands)
            .Options;
        return (new POSContext(options), commands);
    }

    private static readonly Guid Customer = Guid.NewGuid();
    private static readonly Guid Organization = Guid.NewGuid();

    [Fact]
    public async Task Activity_and_store_names_translate()
    {
        var (context, commands) = Offline();
        using var _ = context;
        var points = new LoyaltyPointsRepository(context);

        await points.PageActivityAsync(Customer, 0, 21);
        await points.StoreNamesByTransactionAsync([Guid.NewGuid()]);

        commands.Commands.Should().HaveCount(2);
        commands.Commands[0].Should().Contain("GROUP BY").And.Contain("LoyaltyLedgerEntry");
    }

    [Fact]
    public async Task Balance_lot_and_invariant_queries_translate()
    {
        var (context, commands) = Offline();
        using var _ = context;
        var points = new LoyaltyPointsRepository(context);

        await points.ListSpendableLotsAsync(Customer, DateTimeOffset.UtcNow);
        await points.SumSpendablePointsAsync(Customer, DateTimeOffset.UtcNow);
        await points.SumLedgerBalanceAsync(Customer);
        await points.FindInvariantViolationsAsync(Organization, null);
        await points.FindInvariantViolationsAsync(Organization, Customer);

        commands.Commands.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Raffle_settings_and_notification_queries_translate()
    {
        var (context, commands) = Offline();
        using var _ = context;
        var program = new LoyaltyProgramRepository(context);
        var members = new LoyaltyMemberRepository(context);

        await program.GetSettingValuesAsync(Organization);
        await program.ExpiredPointsByRaffleAsync(Customer);
        await program.ListRafflesForOverviewAsync(Organization, new DateOnly(2026, 12, 1), [Guid.NewGuid()]);
        await program.ListWinsAsync(Customer);
        await program.ListRecentWinnersAsync(Organization, 3);
        await members.FindLatestChallengeAsync(Organization, "+13465550123", OtpPurpose.Login);
        await members.ListNotificationsAsync(Customer, 0, 21);
        await members.CountUnreadNotificationsAsync(Customer);
        await members.FindNotificationAsync(Guid.NewGuid(), Customer);
        await members.FindMemberAsync(m => m.OrganizationId == Organization && m.PhoneE164 == "+13465550123");
        await members.AnyMembersAsync(m => m.OrganizationId == Organization && m.Email == "a@b.c");

        commands.Commands.Should().HaveCountGreaterThan(8);
    }
    [Fact]
    public async Task Register_sale_queries_translate()
    {
        var (context, commands) = Offline();
        using var _ = context;
        var sales = new LoyaltySalesRepository(context);
        var members = new LoyaltyMemberRepository(context);
        var store = Guid.NewGuid();
        var sale = Guid.NewGuid();

        await sales.FindSaleAsync(t => t.StoreId == store && t.PosRef == "R-1" && t.OrganizationId == Organization);
        await sales.FindSaleAsync(t => t.Id == sale, tracked: false);
        await sales.ListSalesAsync(store, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow);
        await sales.HasOpenRefundExceptionAsync(sale);
        await sales.ListRedeemEntriesAsync(sale);
        await sales.ListLotsAsync([Guid.NewGuid(), Guid.NewGuid()]);
        await sales.FindEarnLotIdAsync(sale);
        await members.ListMembersAsync([Customer, Guid.NewGuid()]);

        commands.Commands.Should().HaveCountGreaterThan(6);
        commands.Commands.Should().Contain(c => c.Contains("LoyaltyTransactionLine"));
    }
    [Fact]
    public async Task Admin_queries_translate()
    {
        var (context, commands) = Offline();
        using var _ = context;
        var admin = new LoyaltyAdminRepository(context);
        var store = Guid.NewGuid();
        var sale = Guid.NewGuid();

        await admin.ListSettingsAsync(Organization);
        await admin.ListStoresAsync(Organization);
        await admin.FindStoreAsync(Organization, store);
        await admin.FindStoreProfileAsync(Organization, store);
        await admin.StoreCodeTakenAsync(Organization, "A1", store);
        await admin.SearchMembersAsync(Organization, new MemberSearch(null, null, null, null), 0, 51);
        await admin.SearchMembersAsync(Organization, new MemberSearch("jane", "ABCD2345", "+13465550123", "0123"), 0, 51);
        await admin.ListLotsAsync(Customer);
        await admin.ListRecentEntriesAsync(Customer, 200);
        await admin.FindRefundExceptionAsync(Organization, Guid.NewGuid());
        await admin.ListRefundExceptionsAsync(Organization, RefundExceptionStatus.Logged, store);
        await admin.ListRefundExceptionsAsync(Organization, null, null);
        await admin.FindRefundExceptionSummaryAsync(Organization, Guid.NewGuid());
        await admin.SumActiveRefundCentsAsync(sale);
        await admin.SumApprovedRefundPointsAsync(sale);
        await admin.EarliestRedeemedExpiryAsync(sale);
        await admin.GetReportFiguresAsync(Organization, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow, null);
        await admin.GetReportFiguresAsync(Organization, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow, store);

        commands.Commands.Should().HaveCountGreaterThan(20);
        commands.Commands.Should().Contain(c => c.Contains("LoyaltyRefundException") && c.Contains("LoyaltyTransaction"));
    }
    [Fact]
    public async Task Raffle_promotion_and_job_queries_translate()
    {
        var (context, commands) = Offline();
        using var _ = context;
        var program = new LoyaltyProgramRepository(context);
        var points = new LoyaltyPointsRepository(context);
        var members = new LoyaltyMemberRepository(context);
        var admin = new LoyaltyAdminRepository(context);
        var raffle = Guid.NewGuid();
        var today = new DateOnly(2026, 12, 1);

        await program.FindRaffleAsync(Organization, raffle);
        await program.FindRaffleCoveringAsync(Organization, today);
        await program.LatestPeriodEndBeforeAsync(Organization, today);
        await program.EarliestPeriodStartAfterAsync(Organization, today);
        await program.ListEndedOpenRafflesAsync(Organization, today);
        await program.ListRafflesAsync(Organization);
        await program.ListPoolsAsync(Organization);
        await program.ListWinnersAsync(Organization);
        await program.ListContributionTotalsAsync(raffle, activeOnly: false);
        await program.ListContributionTotalsAsync(raffle, activeOnly: true);
        await program.ListPromotionsAsync(Organization, null, null);
        await program.ListPromotionsAsync(Organization, DateTimeOffset.UtcNow, Guid.NewGuid());
        await program.FindPromotionAsync(Organization, Guid.NewGuid());
        await program.LastPromoPushAsync(Customer);
        await points.ListCustomersWithDueLotsAsync(Organization, DateTimeOffset.UtcNow);
        await points.ListDueLotsAsync(Customer, DateTimeOffset.UtcNow);
        await points.ListReminderLotsAsync(Organization, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7));
        await members.ListOrganizationIdsAsync();
        await admin.ListStoresByIdsAsync(Organization, [Guid.NewGuid()]);

        commands.Commands.Should().HaveCountGreaterThan(18);
    }
}
