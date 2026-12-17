using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Tests.Loyalty;

public class LoyaltyAdminServiceTests
{
    private const long SaleCents = 10_000;

    private sealed record Setup(LoyaltyHarness H, Location Store, User Owner, LoyaltyMember Member)
    {
        public LoyaltyRegisterService Register => H.RegisterAs(Owner.Id, UserRole.Owner);
        public LoyaltyProgramAdminService Program => H.ProgramAdminAs(Owner.Id, UserRole.Owner);
        public LoyaltyCustomerAdminService Customers => H.CustomerAdminAs(Owner.Id, UserRole.Owner);
        public LoyaltyRefundService Refunds => H.RefundsAs(Owner.Id, UserRole.Owner);

        public Task<SaleResult> SellAsync(string posRef, int redeemPoints = 0) => Register.CommitAsync(
            new CommitSaleInput(new SaleInput(Store.Id, Member.CustomerId, [new SaleLineInput("COF", "Coffee", "snacks", 1, SaleCents)], 0, 0, redeemPoints),
                posRef, TransactionSource.Realtime), default);
    }

    private static async Task<Setup> SetupAsync()
    {
        var h = new LoyaltyHarness();
        var store = await h.AddStoreAsync();
        var owner = await h.AddStaffAsync(UserRole.Owner);
        var member = await h.AddMemberAsync();
        return new Setup(h, store, owner, member);
    }

    private static async Task<DomainError> CodeOfAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainError>()).Which;

    // Settings

    [Fact]
    public async Task Settings_list_every_key_with_defaults_and_an_update_changes_only_this_organization()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var other = await s.H.AddOrganizationAsync();
        var otherOwner = await s.H.AddStaffAsync(UserRole.Owner);

        var before = await s.Program.ListSettingsAsync(default);
        var updated = await s.Program.UpdateSettingsAsync(new Dictionary<string, string> { [SettingKeys.EarnPointsPerDollar] = "3" }, default);

        before.Should().HaveCount(SettingKeys.All.Count);
        before.Should().OnlyContain(v => v.UpdatedAt == null);
        updated.Single(v => v.Definition.Key == SettingKeys.EarnPointsPerDollar).Value.Should().Be("3");
        updated.Single(v => v.Definition.Key == SettingKeys.EarnPointsPerDollar).UpdatedAt.Should().NotBeNull();
        (await new LoyaltySettingsService(s.H.UnitOfWork).GetAsync(s.H.Organization.Id, default)).EarnPointsPerDollar.Should().Be(3);
        (await new LoyaltySettingsService(s.H.UnitOfWork).GetAsync(other.Id, default)).EarnPointsPerDollar.Should().Be(1);
        (await s.H.Context.Set<AuditEvent>().SingleAsync()).Action.Should().Be("loyalty.settings.update");
        otherOwner.OrganizationId.Should().Be(s.H.Organization.Id, "the harness adds staff to its own organization");
    }

    [Fact]
    public async Task A_changed_earn_rate_applies_to_the_next_sale()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var one = await s.SellAsync("R-1");

        await s.Program.UpdateSettingsAsync(new Dictionary<string, string> { [SettingKeys.EarnPointsPerDollar] = "2" }, default);
        var two = await s.SellAsync("R-2");

        two.Transaction.PointsEarned.Should().Be(one.Transaction.PointsEarned * 2);
    }

    [Fact]
    public async Task An_invalid_or_unknown_setting_saves_nothing()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var negative = await CodeOfAsync(() => s.Program.UpdateSettingsAsync(new Dictionary<string, string> { [SettingKeys.EarnPointsPerDollar] = "-1" }, default));
        var notNumber = await CodeOfAsync(() => s.Program.UpdateSettingsAsync(new Dictionary<string, string> { [SettingKeys.EarnPointsPerDollar] = "\"x\"" }, default));
        var unknown = await CodeOfAsync(() => s.Program.UpdateSettingsAsync(new Dictionary<string, string> { ["nope"] = "1" }, default));

        new[] { negative, notNumber, unknown }.Should().OnlyContain(e => e.Code == ErrorCodes.SettingInvalid);
        s.H.Context.Set<ProgramSetting>().Should().BeEmpty();
    }

    [Fact]
    public async Task Only_owners_and_admins_use_settings_and_the_ledger_check()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var manager = await s.H.AddStaffAsync(UserRole.Manager, s.Store.Id);
        var asManager = s.H.ProgramAdminAs(manager.Id, UserRole.Manager);

        var settings = await CodeOfAsync(() => asManager.ListSettingsAsync(default));
        var ledger = await CodeOfAsync(() => asManager.CheckLedgerAsync(default));

        settings.Code.Should().Be(ErrorCodes.Forbidden);
        ledger.Code.Should().Be(ErrorCodes.Forbidden);
    }

    // Stores

    [Fact]
    public async Task A_store_profile_is_created_on_first_update_and_the_default_radius_applies_until_set()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var untouched = await s.Program.GetStoreAsync(s.Store.Id, default);
        var updated = await s.Program.UpdateStoreProfileAsync(s.Store.Id, new StoreProfileInput(" main-1 ", 350, true), default);

        untouched.Store.Code.Should().BeNull();
        untouched.GeofenceRadiusM.Should().Be(ProgramSettingsSnapshot.Defaults.GeofenceDefaultRadiusM);
        updated.Store.Code.Should().Be("MAIN-1");
        updated.GeofenceRadiusM.Should().Be(350);
        updated.Store.IsPilot.Should().BeTrue();
        (await s.Program.ListStoresAsync(default)).Should().ContainSingle().Which.Store.Name.Should().Be("Main Street");
    }

    [Fact]
    public async Task A_store_code_is_unique_inside_the_organization_only()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var second = await s.H.AddStoreAsync(name: "Second");
        var foreign = await s.H.AddStoreAsync((await s.H.AddOrganizationAsync()).Id, "Foreign");
        await s.Program.UpdateStoreProfileAsync(s.Store.Id, new StoreProfileInput("A1", null, false), default);

        var clash = await CodeOfAsync(() => s.Program.UpdateStoreProfileAsync(second.Id, new StoreProfileInput("a1", null, false), default));
        var ownStore = await s.Program.UpdateStoreProfileAsync(s.Store.Id, new StoreProfileInput("A1", 100, false), default);
        var notMine = await CodeOfAsync(() => s.Program.UpdateStoreProfileAsync(foreign.Id, new StoreProfileInput("Z9", null, false), default));

        clash.Code.Should().Be(ErrorCodes.ValidationError);
        ownStore.GeofenceRadiusM.Should().Be(100);
        notMine.Code.Should().Be(ErrorCodes.NotFound);
    }

    // Customers

    [Fact]
    public async Task Customer_search_matches_code_phone_fragment_email_and_name_inside_the_organization()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var other = await s.H.AddOrganizationAsync();
        await s.H.AddMemberAsync(other.Id, "+13465550199", "jane.other@example.com");

        var all = await s.Customers.SearchAsync(null, 1, 50, default);
        var byCode = await s.Customers.SearchAsync(s.Member.MemberCode, 1, 50, default);
        var byFragment = await s.Customers.SearchAsync("555-0123", 1, 50, default);
        var byName = await s.Customers.SearchAsync("jan", 1, 50, default);
        var byEmail = await s.Customers.SearchAsync("jane@", 1, 50, default);
        var none = await s.Customers.SearchAsync("zzz", 1, 50, default);

        all.Items.Should().ContainSingle("members of other organizations are not listed");
        foreach (var page in new[] { byCode, byFragment, byName, byEmail })
        {
            page.Items.Should().ContainSingle().Which.Member.CustomerId.Should().Be(s.Member.CustomerId);
        }
        none.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Customer_detail_shows_wallet_lots_and_ledger_and_hides_other_organizations()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        var other = await s.H.AddOrganizationAsync();
        var stranger = await s.H.AddMemberAsync(other.Id, "+13465550199", "stranger@example.com");

        var detail = await s.Customers.GetDetailAsync(s.Member.CustomerId, default);
        var foreign = await CodeOfAsync(() => s.Customers.GetDetailAsync(stranger.CustomerId, default));

        detail.LedgerBalance.Should().Be(sale.Transaction.PointsEarned);
        detail.Wallet.Balance.Should().Be(sale.Transaction.PointsEarned);
        detail.Lots.Should().ContainSingle();
        detail.RecentEntries.Should().ContainSingle();
        foreign.Code.Should().Be(ErrorCodes.CustomerNotFound);
    }

    [Fact]
    public async Task Adjustments_add_and_remove_points_with_a_reason_and_never_go_negative()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var added = await s.Customers.AdjustAsync(s.Member.CustomerId, 500, "Goodwill", default);
        var removed = await s.Customers.AdjustAsync(s.Member.CustomerId, -200, "Correction", default);
        var tooMany = await CodeOfAsync(() => s.Customers.AdjustAsync(s.Member.CustomerId, -301, "Too much", default));
        var zero = await CodeOfAsync(() => s.Customers.AdjustAsync(s.Member.CustomerId, 0, "None", default));
        var noReason = await CodeOfAsync(() => s.Customers.AdjustAsync(s.Member.CustomerId, 10, " ", default));

        added.Should().Be(new AdjustmentResult(500, 0, 500));
        removed.Should().Be(new AdjustmentResult(-200, 500, 300));
        tooMany.Code.Should().Be(ErrorCodes.InsufficientPoints);
        zero.Code.Should().Be(ErrorCodes.ValidationError);
        noReason.Code.Should().Be(ErrorCodes.ValidationError);
        (await s.H.Context.Set<LedgerEntry>().SumAsync(e => e.Points)).Should().Be(300);
        s.H.Context.Set<AuditEvent>().Count(a => a.Action == "loyalty.customer.adjust").Should().Be(2);
    }

    [Fact]
    public async Task Managers_can_search_customers_but_not_adjust_points()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var manager = await s.H.AddStaffAsync(UserRole.Manager, s.Store.Id);
        var asManager = s.H.CustomerAdminAs(manager.Id, UserRole.Manager);

        var page = await asManager.SearchAsync(null, 1, 50, default);
        var adjust = await CodeOfAsync(() => asManager.AdjustAsync(s.Member.CustomerId, 10, "No", default));

        page.Items.Should().ContainSingle();
        adjust.Code.Should().Be(ErrorCodes.Forbidden);
    }

    // Refund exceptions

    [Fact]
    public async Task A_manager_logs_a_refund_for_their_own_store_with_suggested_points()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        var manager = await s.H.AddStaffAsync(UserRole.Manager, s.Store.Id);
        var session = await s.H.AddSessionAsync(manager.Id, s.Store.Id);

        var logged = await s.H.RefundsAs(manager.Id, UserRole.Manager, session).LogAsync(sale.Transaction.Id, SaleCents / 2, "Spilled", default);

        logged.Exception.Status.Should().Be(RefundExceptionStatus.Logged);
        logged.Exception.SuggestedReversePoints.Should().Be(sale.Transaction.PointsEarned / 2);
        logged.Exception.LoggedBy.Should().Be(manager.Id);
        logged.StoreId.Should().Be(s.Store.Id);
        (await s.Refunds.ListAsync(null, null, default)).Should().ContainSingle();
    }

    [Fact]
    public async Task A_manager_cannot_log_a_refund_for_another_store()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        var elsewhere = await s.H.AddStoreAsync(name: "Elsewhere");
        var manager = await s.H.AddStaffAsync(UserRole.Manager, elsewhere.Id);
        var session = await s.H.AddSessionAsync(manager.Id, elsewhere.Id);

        var refused = await CodeOfAsync(() => s.H.RefundsAs(manager.Id, UserRole.Manager, session).LogAsync(sale.Transaction.Id, 100, "Nope", default));
        var seen = await s.H.RefundsAs(manager.Id, UserRole.Manager, session).ListAsync(null, null, default);

        refused.Code.Should().Be(ErrorCodes.ForbiddenStore);
        seen.Should().BeEmpty();
    }

    [Fact]
    public async Task Refunds_are_limited_to_the_payable_amount_and_to_member_sales()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        await s.Refunds.LogAsync(sale.Transaction.Id, SaleCents - 100, "Most", default);

        var tooMuch = await CodeOfAsync(() => s.Refunds.LogAsync(sale.Transaction.Id, 101, "More", default));
        var noNote = await CodeOfAsync(() => s.Refunds.LogAsync(sale.Transaction.Id, 10, " ", default));
        var guest = await s.Register.CommitAsync(
            new CommitSaleInput(new SaleInput(s.Store.Id, null, [new SaleLineInput("COF", "Coffee", "snacks", 1, SaleCents)], 0, 0, 0), "R-2", TransactionSource.Realtime), default);
        var nonMember = await CodeOfAsync(() => s.Refunds.LogAsync(guest.Transaction.Id, 10, "Guest", default));
        var missing = await CodeOfAsync(() => s.Refunds.LogAsync(Guid.NewGuid(), 10, "Ghost", default));

        tooMuch.Code.Should().Be(ErrorCodes.ValidationError);
        noNote.Code.Should().Be(ErrorCodes.ValidationError);
        nonMember.Code.Should().Be(ErrorCodes.ValidationError);
        missing.Code.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Approving_restores_redeemed_points_and_reverses_earned_points_once()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await s.SellAsync("R-1");
        var redeem = (await s.Register.QuoteAsync(new SaleInput(s.Store.Id, s.Member.CustomerId, [new SaleLineInput("COF", "Coffee", "snacks", 1, SaleCents)], 0, 0, 0), default)).Redeem.MinPoints;
        var sale = await s.SellAsync("R-2", redeem);
        var before = (await s.Register.LookupAsync(null, s.Member.PhoneE164, default)).Balance;
        var logged = await s.Refunds.LogAsync(sale.Transaction.Id, SaleCents / 2, "Half back", default);

        var approved = await s.Refunds.ApproveAsync(logged.Exception.Id, null, null, default);
        var again = await CodeOfAsync(() => s.Refunds.ApproveAsync(logged.Exception.Id, null, null, default));

        approved.Exception.Status.Should().Be(RefundExceptionStatus.Approved);
        approved.Exception.FinalReversePoints.Should().Be(logged.Exception.SuggestedReversePoints);
        approved.Exception.FinalRestorePoints.Should().Be(logged.Exception.SuggestedRestorePoints);
        var after = (await s.Register.LookupAsync(null, s.Member.PhoneE164, default)).Balance;
        after.Should().Be(before + logged.Exception.SuggestedRestorePoints - logged.Exception.SuggestedReversePoints + approved.Exception.ShortfallPoints);
        (await s.H.Context.Set<LedgerEntry>().Where(e => e.CustomerId == s.Member.CustomerId).SumAsync(e => e.Points)).Should().Be(after);
        again.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task Approval_overrides_cannot_exceed_what_the_sale_earned_or_redeemed()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        var logged = await s.Refunds.LogAsync(sale.Transaction.Id, 100, "Small", default);

        var tooMuch = await CodeOfAsync(() => s.Refunds.ApproveAsync(logged.Exception.Id, sale.Transaction.PointsEarned + 1, 0, default));
        var negative = await CodeOfAsync(() => s.Refunds.ApproveAsync(logged.Exception.Id, -1, null, default));

        tooMuch.Code.Should().Be(ErrorCodes.ValidationError);
        negative.Code.Should().Be(ErrorCodes.ValidationError);
        (await s.H.Context.Set<RefundException>().SingleAsync()).Status.Should().Be(RefundExceptionStatus.Logged);
    }

    [Fact]
    public async Task Rejecting_leaves_points_alone_and_frees_the_sale_for_a_void()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        var logged = await s.Refunds.LogAsync(sale.Transaction.Id, 100, "Mistake", default);
        var blocked = await CodeOfAsync(() => s.Register.VoidAsync(sale.Transaction.Id, default));

        var rejected = await s.Refunds.RejectAsync(logged.Exception.Id, default);
        var voided = await s.Register.VoidAsync(sale.Transaction.Id, default);

        blocked.Code.Should().Be(ErrorCodes.ValidationError);
        rejected.Exception.Status.Should().Be(RefundExceptionStatus.Rejected);
        voided.Transaction.Status.Should().Be(TransactionStatus.Voided);
    }

    [Fact]
    public async Task Only_owners_and_admins_decide_refunds()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        var logged = await s.Refunds.LogAsync(sale.Transaction.Id, 100, "Small", default);
        var manager = await s.H.AddStaffAsync(UserRole.Manager, s.Store.Id);
        var session = await s.H.AddSessionAsync(manager.Id, s.Store.Id);
        var asManager = s.H.RefundsAs(manager.Id, UserRole.Manager, session);

        var approve = await CodeOfAsync(() => asManager.ApproveAsync(logged.Exception.Id, null, null, default));
        var reject = await CodeOfAsync(() => asManager.RejectAsync(logged.Exception.Id, default));

        approve.Code.Should().Be(ErrorCodes.Forbidden);
        reject.Code.Should().Be(ErrorCodes.Forbidden);
    }

    // Ledger check and report

    [Fact]
    public async Task The_ledger_check_is_clean_after_normal_activity()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        await s.Customers.AdjustAsync(s.Member.CustomerId, 100, "Goodwill", default);
        await s.Register.VoidAsync(sale.Transaction.Id, default);

        var violations = await s.Program.CheckLedgerAsync(default);

        violations.Should().BeEmpty();
    }

    [Fact]
    public async Task The_summary_counts_this_organizations_sales_points_and_members()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        await s.Register.CommitAsync(new CommitSaleInput(new SaleInput(s.Store.Id, null, [new SaleLineInput("COF", "Coffee", "snacks", 1, 500)], 0, 0, 0), "R-2", TransactionSource.Realtime), default);
        var other = await s.H.AddOrganizationAsync();
        await s.H.AddMemberAsync(other.Id, "+13465550199", "stranger@example.com");

        var summary = await s.Program.SummaryAsync(null, null, null, default);
        var forStore = await s.Program.SummaryAsync(null, null, s.Store.Id, default);
        var badRange = await CodeOfAsync(() => s.Program.SummaryAsync(new DateOnly(2025, 1, 1), new DateOnly(2026, 12, 31), null, default));

        summary.Figures.Members.Should().Be(1);
        summary.Figures.Sales.Should().Be(2);
        summary.Figures.MemberSales.Should().Be(1);
        summary.Figures.NetPaidCents.Should().Be(SaleCents + 500);
        summary.Figures.PointsIssued.Should().Be(sale.Transaction.PointsEarned);
        summary.Figures.OutstandingPoints.Should().Be(sale.Transaction.PointsEarned);
        summary.OutstandingLiabilityCents.Should().Be(sale.Transaction.PointsEarned * 100L / 100);
        forStore.StoreId.Should().Be(s.Store.Id);
        badRange.Code.Should().Be(ErrorCodes.ValidationError);
    }
}
