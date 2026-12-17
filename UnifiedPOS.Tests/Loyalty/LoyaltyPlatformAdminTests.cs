using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Tests.Loyalty;

/// <summary>Platform admins work on the organization they name with the rights of its owners and admins.</summary>
public class LoyaltyPlatformAdminTests
{
    private static readonly Guid PlatformUser = Guid.NewGuid();

    private static async Task<DomainError> CodeOfAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainError>()).Which;

    [Fact]
    public async Task Platform_admin_reads_settings_stores_ledger_raffles_and_promotions()
    {
        var h = new LoyaltyHarness();
        var store = await h.AddStoreAsync();

        var program = h.ProgramAdminAs(PlatformUser, UserRole.PlatformAdmin);
        (await program.ListSettingsAsync(default)).Should().NotBeEmpty();
        (await program.ListStoresAsync(default)).Should().Contain(s => s.Store.Id == store.Id);
        (await program.GetStoreAsync(store.Id, default)).Store.Id.Should().Be(store.Id);
        (await program.CheckLedgerAsync(default)).Should().BeEmpty();
        await program.SummaryAsync(null, null, null, default);
        await program.SummaryAsync(null, null, store.Id, default);

        (await h.RafflesAs(PlatformUser, UserRole.PlatformAdmin).ListAsync(default)).Should().NotBeNull();
        (await h.PromotionsAs(PlatformUser, UserRole.PlatformAdmin).ListAsync(default)).Should().NotBeNull();
        (await h.RefundsAs(PlatformUser, UserRole.PlatformAdmin).ListAsync(null, store.Id, default)).Should().BeEmpty();
    }

    [Fact]
    public async Task Platform_admin_searches_and_opens_customers_of_the_named_organization_only()
    {
        var h = new LoyaltyHarness();
        var member = await h.AddMemberAsync();

        var own = h.CustomerAdminAs(PlatformUser, UserRole.PlatformAdmin);
        (await own.SearchAsync(null, 1, 10, default)).Items.Should().Contain(r => r.Member.CustomerId == member.CustomerId);
        (await own.GetDetailAsync(member.CustomerId, default)).Member.CustomerId.Should().Be(member.CustomerId);

        var other = h.CustomerAdminAs(PlatformUser, UserRole.PlatformAdmin, Guid.NewGuid());
        (await other.SearchAsync(null, 1, 10, default)).Items.Should().BeEmpty();
        (await CodeOfAsync(() => other.GetDetailAsync(member.CustomerId, default))).Code.Should().BeOneOf(ErrorCodes.NotFound, ErrorCodes.CustomerNotFound);
    }

    [Fact]
    public async Task Platform_admin_changes_settings_stores_and_points_of_the_named_organization()
    {
        var h = new LoyaltyHarness();
        var store = await h.AddStoreAsync();
        var member = await h.AddMemberAsync();
        var program = h.ProgramAdminAs(PlatformUser, UserRole.PlatformAdmin);

        var updated = await program.UpdateStoreProfileAsync(store.Id, new StoreProfileInput("abc", 100, true), default);
        updated.Store.Code.Should().Be("ABC");

        var adjustment = await h.CustomerAdminAs(PlatformUser, UserRole.PlatformAdmin).AdjustAsync(member.CustomerId, 10, "goodwill", default);
        adjustment.BalanceAfter.Should().Be(adjustment.BalanceBefore + 10);
    }

    [Fact]
    public async Task Platform_admin_changes_only_the_organization_it_names()
    {
        var h = new LoyaltyHarness();
        var member = await h.AddMemberAsync();

        var elsewhere = h.CustomerAdminAs(PlatformUser, UserRole.PlatformAdmin, Guid.NewGuid());
        var failure = await CodeOfAsync(() => elsewhere.AdjustAsync(member.CustomerId, 10, "goodwill", default));
        failure.Code.Should().BeOneOf(ErrorCodes.NotFound, ErrorCodes.CustomerNotFound);
    }

    [Fact]
    public async Task Cashier_still_cannot_read_admin_data()
    {
        var h = new LoyaltyHarness();
        var cashier = await h.AddStaffAsync(UserRole.Cashier);

        (await CodeOfAsync(() => h.ProgramAdminAs(cashier.Id, UserRole.Cashier).ListSettingsAsync(default))).Code.Should().Be(ErrorCodes.Forbidden);
        (await CodeOfAsync(() => h.CustomerAdminAs(cashier.Id, UserRole.Cashier).SearchAsync(null, 1, 10, default))).Code.Should().Be(ErrorCodes.Forbidden);
    }
}
