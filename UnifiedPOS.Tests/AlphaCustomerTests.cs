using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    [Fact]
    public async Task CustomersAreCreatedSearchedUpdatedAndSoftDeletedWithRevisions()
    {
        using var f = await Fixture.Create();
        var org = f.Actor.OrganizationId;
        var created = Assert.IsType<CustomerView>((await f.Service.CreateCustomerAsync(org, new() { Name = " Ana Ruiz ", Phone = "+1 555-0100", Email = "Ana@Example.COM" }, Key(), default)).data);
        Assert.Equal(("Ana Ruiz", "ana@example.com", 1L), (created.Name, created.Email, created.Revision));
        await AssertStatus(409, () => f.Service.CreateCustomerAsync(org, new() { Name = "Other", Phone = "+1 555-0100" }, Key(), default));
        await AssertStatus(400, () => f.Service.CreateCustomerAsync(org, new() { Name = "Bad", Phone = "abc" }, Key(), default));

        var found = Assert.Single(Assert.IsType<DataListResponse<CustomerView>>((await f.Service.CustomersAsync(org, new() { SearchString = "555" }, default)).data).Items);
        Assert.Equal(created.Id, found.Id);

        await AssertStatus(403, () => f.Service.UpdateCustomerAsync(created.Id, new() { Name = "Ana R", ExpectedRevision = 1 }, Key(), default));
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(409, () => manager.UpdateCustomerAsync(created.Id, new() { Name = "Ana R", ExpectedRevision = 9 }, Key(), default));
        var updated = Assert.IsType<CustomerView>((await manager.UpdateCustomerAsync(created.Id, new() { Name = "Ana R", Phone = "+1 555-0100", ExpectedRevision = 1 }, Key(), default)).data);
        Assert.Equal(2, updated.Revision);

        await manager.DeleteCustomerAsync(created.Id, new() { ExpectedRevision = 2 }, Key(), default);
        await AssertStatus(404, () => f.Service.CustomerAsync(created.Id, default));
        Assert.Empty(Assert.IsType<DataListResponse<CustomerView>>((await f.Service.CustomersAsync(org, new(), default)).data).Items);
        Assert.IsType<CustomerView>((await f.Service.CreateCustomerAsync(org, new() { Name = "Reuse", Phone = "+1 555-0100" }, Key(), default)).data);
        Assert.False(await f.Context.Set<AuditEvent>().AnyAsync(x => x.Action.StartsWith("Alpha.Customer") && x.Reason != null && x.Reason.Contains("555")));
    }

    [Fact]
    public async Task PlatformCreatesAndUpdatesCustomersInExplicitTargetOrganizations()
    {
        using var f = await Fixture.Create();
        var orgA = f.Actor.OrganizationId;
        var orgB = new Organization { Name = "Other retail", Currency = "PKR" };
        f.Context.Add(orgB);
        await f.Context.SaveChangesAsync();
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);

        var created = Assert.IsType<CustomerView>((await service.CreateCustomerAsync(orgA, new() { Name = "Ana", Phone = "+1 555-0100" }, Key(), default)).data);
        Assert.Equal(orgA, created.OrganizationId);
        Assert.Equal(orgA, (await f.Context.Set<Customer>().SingleAsync(x => x.Id == created.Id)).OrganizationId);
        Assert.True(await f.Context.Set<AuditEvent>().AnyAsync(x => x.Action == "Alpha.Customer.Created" && x.ActorId == platform.User.Id && x.OrganizationId == orgA && x.EntityId == created.Id));

        await AssertStatus(409, () => service.CreateCustomerAsync(orgA, new() { Name = "Dup", Phone = "+1 555-0100" }, Key(), default));
        Assert.Equal(orgB.Id, Assert.IsType<CustomerView>((await service.CreateCustomerAsync(orgB.Id, new() { Name = "Ana B", Phone = "+1 555-0100" }, Key(), default)).data).OrganizationId);
        await AssertStatus(404, () => service.CreateCustomerAsync(Guid.NewGuid(), new() { Name = "Nobody" }, Key(), default));

        await AssertStatus(409, () => service.UpdateCustomerAsync(created.Id, new() { Name = "Ana R", ExpectedRevision = 5 }, Key(), default));
        var updated = Assert.IsType<CustomerView>((await service.UpdateCustomerAsync(created.Id, new() { Name = "Ana R", Phone = "+1 555-0100", ExpectedRevision = 1 }, Key(), default)).data);
        Assert.Equal((2L, orgA), (updated.Revision, updated.OrganizationId));
        Assert.True(await f.Context.Set<AuditEvent>().AnyAsync(x => x.Action == "Alpha.Customer.Updated" && x.ActorId == platform.User.Id && x.OrganizationId == orgA));
        await AssertStatus(403, () => service.DeleteCustomerAsync(created.Id, new() { ExpectedRevision = 2 }, Key(), default));

        Assert.Equal(1, Assert.IsType<DataListResponse<CustomerView>>((await service.CustomersAsync(orgA, new(), default)).data).TotalCount);
        await AssertStatus(403, () => f.Service.CreateCustomerAsync(orgB.Id, new() { Name = "Cross" }, Key(), default));
    }

    [Fact]
    public async Task DraftSnapshotsCustomerNameAndRejectsForeignCustomer()
    {
        using var f = await Fixture.Create();
        var customer = Assert.IsType<CustomerView>((await f.Service.CreateCustomerAsync(f.Actor.OrganizationId, new() { Name = "Sam" }, Key(), default)).data);
        var input = f.Input();
        input.CustomerId = Guid.NewGuid();
        await AssertStatus(400, () => f.Service.SaveDraftAsync(Guid.NewGuid(), input, Key(), default));
        input.CustomerId = customer.Id;
        var id = Guid.NewGuid();
        var draft = Assert.IsType<DraftView>((await f.Service.SaveDraftAsync(id, input, Key(), default)).data);
        Assert.Equal((customer.Id, "Sam"), (draft.CustomerId, draft.CustomerName));
    }
}
