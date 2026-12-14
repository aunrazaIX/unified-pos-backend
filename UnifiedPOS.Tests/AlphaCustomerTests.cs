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
    public async Task PlatformReadsCustomersButCannotCreate()
    {
        using var f = await Fixture.Create();
        var platform = await f.AddActor(UserRole.PlatformAdmin);
        var service = f.For(platform.User, platform.Session);
        await AssertStatus(403, () => service.CreateCustomerAsync(f.Actor.OrganizationId, new() { Name = "Nope" }, Key(), default));
        Assert.Empty(Assert.IsType<DataListResponse<CustomerView>>((await service.CustomersAsync(f.Actor.OrganizationId, new(), default)).data).Items);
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
