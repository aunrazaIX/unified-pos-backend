using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Fact]
    public async Task AuditEventsAreScopedByPersonaAndFilterable()
    {
        using var f = await Fixture.Create();
        var org = f.Actor.OrganizationId;
        f.Context.AddRange(
            new AuditEvent { OrganizationId = org, LocationId = f.Store.Id, ActorId = f.Actor.Id, Action = "Alpha.Stock.Adjusted", EntityId = Guid.NewGuid(), Reason = "received" },
            new AuditEvent { OrganizationId = org, LocationId = null, ActorId = f.Actor.Id, Action = "Alpha.Discount.Created", EntityId = Guid.NewGuid() },
            new AuditEvent { OrganizationId = Guid.NewGuid(), LocationId = null, ActorId = f.Actor.Id, Action = "Alpha.Stock.Adjusted", EntityId = Guid.NewGuid() });
        await f.Context.SaveChangesAsync();

        await AssertStatus(403, () => f.Service.AuditEventsAsync(org, new(), new(), default));
        var owner = await f.AddActor(UserRole.Owner);
        var all = Assert.IsType<DataListResponse<AuditEventView>>((await f.For(owner.User, owner.Session).AuditEventsAsync(org, new(), new(), default)).data);
        Assert.Equal(2, all.TotalCount);
        var stock = Assert.Single(Assert.IsType<DataListResponse<AuditEventView>>((await f.For(owner.User, owner.Session).AuditEventsAsync(org, new() { Action = "Alpha.Stock" }, new(), default)).data).Items);
        Assert.False(string.IsNullOrEmpty(stock.ActorName));
        await AssertStatus(400, () => f.For(owner.User, owner.Session).AuditEventsAsync(org, new() { Action = "x'; --" }, new(), default));

        var manager = await SelectedManagerAsync(f);
        var scoped = Assert.IsType<DataListResponse<AuditEventView>>((await manager.AuditEventsAsync(org, new(), new(), default)).data);
        Assert.All(scoped.Items, x => Assert.Equal(f.Store.Id, x.StoreId));
        await AssertStatus(403, () => manager.AuditEventsAsync(org, new() { StoreId = Guid.NewGuid() }, new(), default));

        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        Assert.True(Assert.IsType<DataListResponse<AuditEventView>>((await f.For(platform.User, platform.Session).AuditEventsAsync(org, new(), new(), default)).data).TotalCount >= 2);
    }
}
