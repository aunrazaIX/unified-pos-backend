using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.DTOs;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OrganizationDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Theory]
    [InlineData(false, 1800, TaxMode.Exclusive, 100, 100, 0, 100)]
    [InlineData(false, 1800, TaxMode.Inclusive, 118, 118, 0, 118)]
    [InlineData(true, 1800, TaxMode.Exclusive, 100, 100, 18, 118)]
    [InlineData(true, 1800, TaxMode.Inclusive, 118, 100, 18, 118)]
    [InlineData(true, 0, TaxMode.Exclusive, 125, 125, 0, 125)]
    [InlineData(true, 0, TaxMode.Inclusive, 125, 125, 0, 125)]
    [InlineData(true, 125, TaxMode.Exclusive, 10000, 10000, 125, 10125)]
    [InlineData(true, 125, TaxMode.Inclusive, 10000, 9877, 123, 10000)]
    [InlineData(true, 5000, TaxMode.Exclusive, 1, 1, 1, 2)]
    [InlineData(true, 4999, TaxMode.Exclusive, 1, 1, 0, 1)]
    [InlineData(true, 10000, TaxMode.Inclusive, 1, 0, 1, 1)]
    [InlineData(true, 9999, TaxMode.Inclusive, 1, 1, 0, 1)]
    [InlineData(true, 1800, TaxMode.Exclusive, 0, 0, 0, 0)]
    public void TaxUsesCartLevelHalfUpRounding(bool enabled, int rate, TaxMode mode, long entered, long subtotal, long tax, long total)
    {
        var result = AlphaTaxCalculator.Calculate(entered, enabled, rate, mode);
        Assert.Equal(subtotal, result.SubtotalCents);
        Assert.Equal(tax, result.TaxAmountCents);
        Assert.Equal(total, result.TotalCents);
        Assert.Equal(enabled ? rate : 0, result.TaxRateBasisPoints);
    }

    [Theory]
    [InlineData(long.MaxValue, true, 10000, TaxMode.Exclusive)]
    [InlineData(-1, false, 0, TaxMode.Exclusive)]
    [InlineData(10000000000L, true, 1, TaxMode.Exclusive)]
    [InlineData(1, true, -1, TaxMode.Exclusive)]
    [InlineData(1, true, 10001, TaxMode.Exclusive)]
    [InlineData(1, true, 100, (TaxMode)99)]
    public void TaxRejectsLimitsBeforeArithmetic(long entered, bool enabled, int rate, TaxMode mode) =>
        Assert.Equal(400, Assert.Throws<PosException>(() => AlphaTaxCalculator.Calculate(entered, enabled, rate, mode)).StatusCode);

    [Fact]
    public void MaximumTaxOffAndInclusiveAmountsRemainSupported()
    {
        Assert.Equal(10000000000L, AlphaTaxCalculator.Calculate(10000000000L, false, 10000, TaxMode.Exclusive).TotalCents);
        Assert.Equal(10000000000L, AlphaTaxCalculator.Calculate(10000000000L, true, 10000, TaxMode.Inclusive).TotalCents);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LocationRequest>("{\"TaxRateBasisPoints\":1800.5}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LocationRequest>("{\"TaxMode\":0.5}"));
    }

    private static LocationRequest StoreTaxInput(bool enabled, int rate, TaxMode mode) => new()
    {
        Name = "Store", Address = "Main road", IsActive = true,
        TaxEnabled = enabled, TaxRateBasisPoints = rate, TaxMode = mode
    };

    private static async Task SetTax(Fixture f, bool enabled, int rate, TaxMode mode)
    {
        var admin = await f.AddActor(UserRole.Admin);
        await f.For(admin.User, admin.Session).SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, StoreTaxInput(enabled, rate, mode), Key(), default);
    }

    private static async Task<QuoteView> Quote(Fixture f, Guid id, DraftInput input) =>
        Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(id, input, Key(), default)).data);

    [Theory]
    [InlineData(TaxMode.Exclusive, 295, 250, 45)]
    [InlineData(TaxMode.Inclusive, 250, 212, 38)]
    public async Task QuoteSaveAndCompletionPersistAuthoritativeTax(TaxMode mode, long total, long subtotal, long tax)
    {
        using var f = await Fixture.Create();
        await SetTax(f, true, 1800, mode);
        var id = Guid.NewGuid(); var input = f.Input();
        var quote = await Quote(f, id, input);
        Assert.Empty(await f.Context.Set<CheckoutDraft>().ToListAsync());
        Assert.Equal(total, quote.TotalCents); Assert.Equal(tax, quote.TaxAmountCents);
        input.QuoteId = quote.QuoteId; input.PlannedCashCents = total; input.PlannedCardCents = 0;
        var saveKey = Key();
        var saved = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, input, saveKey, default)).data);
        await f.Service.SaveDraftAsync(id, input, saveKey, default);
        Assert.Equal(subtotal, saved.SubtotalCents); Assert.Equal(tax, saved.TaxAmountCents);
        Assert.Equal(1800, saved.TaxRateBasisPoints); Assert.True(saved.TaxEnabled); Assert.Null(saved.CompletedAt);
        var completeKey = Key();
        await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, completeKey, default);
        await SetTax(f, true, 1000, TaxMode.Exclusive);
        await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, completeKey, default);
        var completed = Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, Key(), default)).data);
        Assert.Equal(total, completed.TotalCents); Assert.Equal(tax, completed.TaxAmountCents); Assert.Equal(1800, completed.TaxRateBasisPoints);
        var listed = Assert.IsType<DataListResponse<DraftView>>((await f.Service.DraftsAsync(f.Actor.OrganizationId, null, true, new(), default)).data);
        Assert.Equal(tax, Assert.Single(listed.Items).TaxAmountCents);
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
    }

    [Fact]
    public async Task TaxOffIgnoresNotesAndPreservesOldClientSave()
    {
        using var f = await Fixture.Create();
        var store = await f.Context.Set<Location>().SingleAsync(); store.TaxSettingsNotes = "18% inclusive"; store.TaxRate = 0.18m;
        await f.Context.SaveChangesAsync();
        var view = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(Guid.NewGuid(), f.Input(), Key(), default)).data);
        Assert.False(view.TaxEnabled); Assert.Equal(0, view.TaxAmountCents); Assert.Equal(250, view.SubtotalCents); Assert.Equal(250, view.TotalCents);
    }

    [Fact]
    public async Task TaxChangeRequiresQuoteReviewAndResaveAndRejectsOldQuotes()
    {
        using var f = await Fixture.Create(); var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        var input = f.Input(); input.ExpectedRevision = 1;
        var oldQuote = await Quote(f, id, input);
        await SetTax(f, true, 1800, TaxMode.Exclusive);
        await AssertStatus(409, () => f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = 1 }, Key(), default));
        input.QuoteId = oldQuote.QuoteId;
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        input.QuoteId = null;
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        input.QuoteId = (await Quote(f, id, input)).QuoteId;
        await AssertStatus(400, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        input.PlannedCashCents = 295; input.PlannedCardCents = 0;
        var saved = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, input, Key(), default)).data);
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, Key(), default);
    }

    [Fact]
    public async Task QuotesBindLinesCurrencyRevisionCashierRegisterAndExpiry()
    {
        using var f = await Fixture.Create(); await SetTax(f, true, 125, TaxMode.Exclusive);
        var id = Guid.NewGuid(); var input = f.Input();
        var quoteKey = Key();
        var quoted = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(id, input, quoteKey, default)).data);
        await f.Service.QuoteDraftAsync(id, input, quoteKey, default);
        Assert.Single(await f.Context.Set<CheckoutQuote>().ToListAsync());
        input.QuoteId = quoted.QuoteId;
        // A PKR catalog price can never be charged in another currency.
        input.Currency = "USD";
        await AssertStatus(400, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        input.Currency = "PKR"; input.Lines[0].UnitPriceCents++; input.Lines[0].PriceOverrideReason = "Damaged packaging";
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        input.Lines[0].UnitPriceCents--; input.Lines[0].PriceOverrideReason = null;
        await AssertStatus(409, () => f.Service.SaveDraftAsync(Guid.NewGuid(), input, Key(), default));
        // Expiration is simulated by inserting an already expired immutable quote.
        f.Context.Add(new CheckoutQuote { Id = Guid.NewGuid(), DraftId = id, CashierId = f.Actor.Id, RegisterId = f.Register.Id,
            Fingerprint = (await f.Context.Set<CheckoutQuote>().AsNoTracking().SingleAsync()).Fingerprint, ExpiresOn = DateTime.UtcNow.AddSeconds(-1) });
        await f.Context.SaveChangesAsync();
        input.QuoteId = (await f.Context.Set<CheckoutQuote>().SingleAsync(x => x.ExpiresOn < DateTime.UtcNow)).Id;
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        var other = await f.AddActor(UserRole.Cashier);
        f.Context.Add(new UserRegister { UserId = other.User.Id, RegisterId = f.Register.Id });
        await f.Context.SaveChangesAsync();
        input.QuoteId = quoted.QuoteId;
        await AssertStatus(409, () => f.For(other.User, other.Session).SaveDraftAsync(id, input, Key(), default));
        input.ExpectedRevision = 9;
        await AssertStatus(409, () => f.Service.QuoteDraftAsync(id, input, Key(), default));
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Cashier)]
    public async Task OnlyOwnOrganizationAdminsMayConfigureTax(UserRole role)
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(role);
        await AssertStatus(403, () => f.For(actor.User, actor.Session).SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, StoreTaxInput(true, 1800, TaxMode.Exclusive), Key(), default));
        var foreign = await f.AddActor(UserRole.Admin, true);
        await AssertStatus(403, () => f.For(foreign.User, foreign.Session).SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, StoreTaxInput(true, 1800, TaxMode.Exclusive), Key(), default));
    }

    [Fact]
    public async Task StoreTaxValidationReadPermissionsAndOmittedUpdateFields()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        await AssertStatus(400, () => service.SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, StoreTaxInput(true, 10001, TaxMode.Exclusive), Key(), default));
        await AssertStatus(400, () => service.SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, StoreTaxInput(true, 100, (TaxMode)2), Key(), default));
        var incomplete = StoreTaxInput(true, 100, TaxMode.Exclusive); incomplete.TaxEnabled = null;
        await AssertStatus(400, () => service.SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, incomplete, Key(), default));
        await service.SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, StoreTaxInput(true, 125, TaxMode.Inclusive), Key(), default);
        await service.SaveStoreAsync(f.Actor.OrganizationId, f.Store.Id, new LocationRequest { Name = "Renamed", Address = "Road", IsActive = true }, Key(), default);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var view = Assert.IsType<StoreView>((await f.For(platform.User, platform.Session).InspectRecordAsync("store", f.Store.Id, default)).data);
        Assert.True(view.TaxEnabled); Assert.Equal(125, view.TaxRateBasisPoints); Assert.Equal(TaxMode.Inclusive, view.TaxMode); Assert.Equal(1, view.TaxConfigurationRevision);
        var created = Assert.IsType<StoreView>((await service.SaveStoreAsync(f.Actor.OrganizationId, null, new LocationRequest { Name = "New", Address = "Road", IsActive = true }, Key(), default)).data);
        Assert.False(created.TaxEnabled); Assert.Equal(0, created.TaxRateBasisPoints);
    }

    [Fact]
    public async Task RegisterStoreIsAuthoritativeAndCrossStoreAccessIsDenied()
    {
        using var f = await Fixture.Create(); await SetTax(f, true, 1800, TaxMode.Exclusive);
        var second = new Location { OrganizationId = f.Actor.OrganizationId, Name = "Other store", IsActive = true, TaxEnabled = true, TaxRateBasisPoints = 500, TaxMode = TaxMode.Inclusive, TaxConfigurationRevision = 1 };
        var register = new Register { LocationId = second.Id, Name = "Other register", IsActive = true };
        f.Context.AddRange(second, register); await f.Context.SaveChangesAsync();
        var input = f.Input(); input.RegisterId = register.Id;
        await AssertStatus(403, () => f.Service.QuoteDraftAsync(Guid.NewGuid(), input, Key(), default));
        var actor = await f.AddActor(UserRole.Cashier);
        var user = await f.Context.Set<User>().Include(x => x.Locations).Include(x => x.Registers).SingleAsync(x => x.Id == actor.User.Id);
        user.Locations.Clear(); user.Registers.Clear(); user.Locations.Add(new() { UserId = user.Id, LocationId = second.Id }); user.Registers.Add(new() { UserId = user.Id, RegisterId = register.Id });
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var service = f.For(actor.User, actor.Session);
        var quote = Assert.IsType<QuoteView>((await service.QuoteDraftAsync(Guid.NewGuid(), input, Key(), default)).data);
        Assert.Equal(second.Id, quote.StoreId); Assert.Equal(250, quote.TotalCents); Assert.Equal(12, quote.TaxAmountCents); Assert.Equal(500, quote.TaxRateBasisPoints);
        var ownQuote = await Quote(f, Guid.NewGuid(), f.Input()); Assert.Equal(295, ownQuote.TotalCents); Assert.Equal(45, ownQuote.TaxAmountCents);
    }
    [Fact]
    public async Task ChangedThenRestoredSettingsStillInvalidateDraftAndQuote()
    {
        using var f = await Fixture.Create();
        var id = Guid.NewGuid(); var input = f.Input();
        await f.Service.SaveDraftAsync(id, input, Key(), default);
        input.ExpectedRevision = 1;
        var old = await Quote(f, id, input);
        await SetTax(f, true, 1800, TaxMode.Exclusive);
        await SetTax(f, false, 0, TaxMode.Exclusive);
        await AssertStatus(409, () => f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = 1 }, Key(), default));
        input.QuoteId = old.QuoteId;
        await AssertStatus(409, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        var fresh = await Quote(f, id, input);
        Assert.False(fresh.TaxEnabled); Assert.Equal(0, fresh.TaxAmountCents); Assert.Equal(250, fresh.TotalCents);
        input.QuoteId = fresh.QuoteId;
        var saved = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, input, Key(), default)).data);
        await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, Key(), default);
    }

    [Fact]
    public async Task QuoteRejectsMalformedLinesAndOverflowingAllocationsWithoutWritingDrafts()
    {
        using var f = await Fixture.Create(); var input = f.Input(); var id = Guid.NewGuid();
        input.Lines[0].UnitPriceCents = long.MaxValue;
        await AssertStatus(400, () => f.Service.QuoteDraftAsync(id, input, Key(), default));
        input = f.Input(); input.Lines = null!;
        await AssertStatus(400, () => f.Service.QuoteDraftAsync(id, input, Key(), default));
        input = f.Input(); input.Lines = [input.Lines[0], input.Lines[0]];
        await AssertStatus(400, () => f.Service.QuoteDraftAsync(id, input, Key(), default));
        input = f.Input(); input.PlannedCashCents = long.MaxValue; input.PlannedCardCents = long.MaxValue;
        await AssertStatus(400, () => f.Service.SaveDraftAsync(id, input, Key(), default));
        Assert.Empty(await f.Context.Set<CheckoutDraft>().ToListAsync());
        Assert.Empty(await f.Context.Set<CheckoutQuote>().ToListAsync());
    }

    [SqlServerFact]
    public async Task TaxMigrationPreservesHistoricalTotalsAndEnforcesDatabaseConstraints()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
            { InitialCatalog = "UnifiedPOS_TaxMigrationTest_" + Guid.NewGuid().ToString("N") };
        await using var db = new POSContext(new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString).Options);
        try
        {
            await db.GetService<IMigrator>().MigrateAsync("20261130105259_AlphaAccountAndStoreMetadata");
            var org = Guid.NewGuid(); var store = Guid.NewGuid(); var user = Guid.NewGuid(); var register = Guid.NewGuid();
            var open = Guid.NewGuid(); var completed = Guid.NewGuid(); var time = DateTime.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Organization] ([Id],[Name],[Currency],[CreatedOn],[ModifiedOn]) VALUES ({org},N'Upgrade test',N'PKR',{time},{time});
                INSERT INTO [Location] ([Id],[OrganizationId],[Name],[Address],[TimeZoneId],[ReceiptHeader],[Hours],[TaxRate],[IsActive],[CreatedOn],[ModifiedOn],[City],[Country],[PostalCode],[ReceiptSettingsNotes],[Region],[TaxSettingsNotes])
                VALUES ({store},{org},N'Store',N'Road',N'UTC',N'',N'',0.18,1,{time},{time},N'',N'',N'',N'',N'',N'18%');
                INSERT INTO [User] ([Id],[OrganizationId],[UserName],[NormalizedUserName],[PasswordHash],[Role],[IsActive],[FailedAttempts],[CreatedOn],[ModifiedOn],[DisplayName])
                VALUES ({user},{org},N'upgrade',N'UPGRADE',N'unused-test-hash',3,1,0,{time},{time},N'');
                INSERT INTO [Register] ([Id],[LocationId],[Name],[IsActive],[CreatedOn],[ModifiedOn]) VALUES ({register},{store},N'Register',1,{time},{time});
                INSERT INTO [CheckoutDraft] ([Id],[OrganizationId],[StoreId],[RegisterId],[CashierId],[Currency],[CashierName],[RegisterName],[TotalCents],[PlannedCashCents],[PlannedCardCents],[Revision],[CreatedOn],[ModifiedOn],[CompletedOn])
                VALUES ({open},{org},{store},{register},{user},N'PKR',N'Cashier',N'Register',250,200,50,1,{time},{time},NULL),
                       ({completed},{org},{store},{register},{user},N'USD',N'Cashier',N'Register',777,777,0,2,{time},{time},{time});
                """);
            // Execute the deployment script as batches too: new-column backfills must work
            // under SQL Server compilation rules in the idempotent script, not only MigrateAsync.
            var script = db.GetService<IMigrator>().GenerateScript("20261130105259_AlphaAccountAndStoreMetadata", options: MigrationsSqlGenerationOptions.Idempotent);
            await db.Database.OpenConnectionAsync();
            try
            {
                foreach (var batch in System.Text.RegularExpressions.Regex.Split(script, @"^GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    if (!string.IsNullOrWhiteSpace(batch)) await db.Database.ExecuteSqlRawAsync(batch);
                // Reapplying the same reviewed deployment script must not change history or totals.
                foreach (var batch in System.Text.RegularExpressions.Regex.Split(script, @"^GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    if (!string.IsNullOrWhiteSpace(batch)) await db.Database.ExecuteSqlRawAsync(batch);
            }
            finally { await db.Database.CloseConnectionAsync(); }
            var rows = await db.Set<CheckoutDraft>().AsNoTracking().ToListAsync();
            foreach (var row in rows) { Assert.Equal(row.TotalCents, row.SubtotalCents); Assert.Equal(0, row.TaxAmountCents); Assert.False(row.TaxEnabled); Assert.Equal(0, row.TaxRateBasisPoints); }
            var history = rows.Single(x => x.Id == completed);
            Assert.Equal(777, history.TotalCents); Assert.Equal("USD", history.Currency); Assert.Equal(2, history.Revision); Assert.NotNull(history.CompletedOn);
            Assert.False((await db.Set<Location>().SingleAsync()).TaxEnabled);
            Assert.Equal(0.18m, (await db.Set<Location>().SingleAsync()).TaxRate);
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE [CheckoutDraft] SET [TaxAmountCents] = 1 WHERE [Id] = {open}"));
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE [Location] SET [TaxRateBasisPoints] = 10001 WHERE [Id] = {store}"));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    [SqlServerFact]
    public async Task RelationalQuoteSaveAndTaxChangeRequireReview()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
            { InitialCatalog = "UnifiedPOS_TaxWorkflowTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        await using var cleanup = new POSContext(options);
        try
        {
            using var f = await Fixture.Create(options);
            await SetTax(f, true, 1800, TaxMode.Exclusive);
            var id = Guid.NewGuid(); var input = f.Input(); var quote = await Quote(f, id, input);
            input.QuoteId = quote.QuoteId; input.PlannedCashCents = quote.TotalCents; input.PlannedCardCents = 0;
            var saved = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, input, Key(), default)).data);
            await SetTax(f, true, 125, TaxMode.Inclusive);
            await AssertStatus(409, () => f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, Key(), default));
            input.ExpectedRevision = saved.Revision;
            var reviewed = await Quote(f, id, input);
            input.QuoteId = reviewed.QuoteId; input.PlannedCashCents = reviewed.TotalCents;
            saved = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, input, Key(), default)).data);
            var key = Key();
            await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, key, default);
            await f.Service.CompleteDraftAsync(id, new() { ExpectedRevision = saved.Revision }, key, default);
            f.Context.ChangeTracker.Clear();
            var complete = await f.Context.Set<CheckoutDraft>().SingleAsync();
            Assert.Equal(reviewed.TaxAmountCents, complete.TaxAmountCents); Assert.Equal(reviewed.TotalCents, complete.TotalCents);
            complete.TaxAmountCents++;
            await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
        }
        finally { await cleanup.Database.EnsureDeletedAsync(); }
    }

}
