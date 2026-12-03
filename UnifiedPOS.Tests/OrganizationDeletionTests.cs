using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Fact]
    public async Task OrganizationDeletionRequiresPlatformAdminAndProtectsPlatformAccounts()
    {
        using var f = await Fixture.Create();
        await AssertStatus(403, () => f.Service.DeleteRecordAsync("organization", f.Actor.OrganizationId, Key(), default));
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        await AssertStatus(409, () => service.DeleteRecordAsync("organization", platform.User.OrganizationId, Key(), default));
        await AssertStatus(404, () => service.DeleteRecordAsync("organization", Guid.NewGuid(), Key(), default));
        Assert.True(await f.Context.Set<Organization>().AnyAsync(x => x.Id == platform.User.OrganizationId));
    }

    [SqlServerFact]
    public async Task OrganizationDeletionPurgesCompletedCheckoutAndPreservesOtherTenantAndRetry()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
            { InitialCatalog = "UnifiedPOS_DeletionTest_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure()).Options;
        try
        {
            using var f = await Fixture.Create(options);
            var platform = await f.AddActor(UserRole.PlatformAdmin, true);
            var service = f.For(platform.User, platform.Session);
            var draftId = Guid.NewGuid();
            await f.Service.SaveDraftAsync(draftId, f.Input(), Key(), default);
            var draft = await f.Context.Set<CheckoutDraft>().SingleAsync(x => x.Id == draftId);
            await f.Service.CompleteDraftAsync(draftId, new() { ExpectedRevision = draft.Revision }, Key(), default);
            var key = Key();
            await service.DeleteRecordAsync("organization", f.Actor.OrganizationId, key, default);
            await service.DeleteRecordAsync("organization", f.Actor.OrganizationId, key, default);
            Assert.False(await f.Context.Set<Organization>().AnyAsync(x => x.Id == f.Actor.OrganizationId));
            Assert.Empty(await f.Context.Set<CheckoutDraft>().ToListAsync());
            Assert.Empty(await f.Context.Set<CheckoutDraftLine>().ToListAsync());
            Assert.Empty(await f.Context.Set<CheckoutQuote>().ToListAsync());
            Assert.Empty(await f.Context.Set<Product>().ToListAsync());
            Assert.Empty(await f.Context.Set<Location>().ToListAsync());
            Assert.False(await f.Context.Set<User>().AnyAsync(x => x.OrganizationId == f.Actor.OrganizationId));
            Assert.True(await f.Context.Set<Organization>().AnyAsync(x => x.Id == platform.User.OrganizationId));
            Assert.False((await f.Context.Set<Session>().SingleAsync(x => x.Id == platform.Session.Id)).Revoked);
            Assert.Contains(await f.Context.Set<AuditEvent>().ToListAsync(), x => x.Action == "Alpha.Organization.Deleted" && x.EntityId == f.Actor.OrganizationId && x.OrganizationId == platform.User.OrganizationId);
        }
        finally
        {
            await using var cleanup = new POSContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
