using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Tests.Loyalty;

public class LoyaltyJobsAndRafflesTests
{
    private const long SaleCents = 10_000;

    private sealed record Setup(LoyaltyHarness H, Location Store, User Owner, LoyaltyMember Member)
    {
        public LoyaltyRegisterService Register => H.RegisterAs(Owner.Id, UserRole.Owner);

        public Task<SaleResult> SellAsync(string posRef) => Register.CommitAsync(
            new CommitSaleInput(new SaleInput(Store.Id, Member.CustomerId, [new SaleLineInput("COF", "Coffee", "snacks", 1, SaleCents)], 0, 0, 0),
                posRef, TransactionSource.Realtime), default);

        public Task<int> LedgerSumAsync() => H.Context.Set<LedgerEntry>().Where(e => e.CustomerId == Member.CustomerId).SumAsync(e => e.Points);
    }

    private static async Task<Setup> SetupAsync()
    {
        var h = new LoyaltyHarness();
        var store = await h.AddStoreAsync();
        var owner = await h.AddStaffAsync(UserRole.Owner);
        return new Setup(h, store, owner, await h.AddMemberAsync());
    }

    private static async Task<DomainError> CodeOfAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainError>()).Which;

    // Expiry

    [Fact]
    public async Task Expired_points_leave_the_wallet_count_toward_the_raffle_and_the_job_is_idempotent()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.SellAsync("R-1");
        s.H.Clock.Advance(TimeSpan.FromDays(100));

        var first = await s.H.Expiry.ExpireDueLotsAsync(s.H.Organization.Id, default);
        var second = await s.H.Expiry.ExpireDueLotsAsync(s.H.Organization.Id, default);

        first.Should().Be(new ExpiryRunResult(1, 1, sale.Transaction.PointsEarned));
        second.Should().Be(new ExpiryRunResult(0, 0, 0));
        (await s.LedgerSumAsync()).Should().Be(0);
        (await s.H.Context.Set<PointLot>().SingleAsync()).Status.Should().Be(PointLotStatus.Expired);
        (await s.H.Context.Set<RaffleContribution>().SingleAsync()).ExpiredPoints.Should().Be(sale.Transaction.PointsEarned);
        s.H.Context.Set<Notification>().Count(n => n.Type == NotificationType.PointsExpired).Should().Be(1);
        (await s.H.Jobs.RunAsync(s.H.Organization.Id, JobNames.ExpirePoints, default)).Expiry!.Points.Should().Be(0);
    }

    [Fact]
    public async Task The_expiry_job_leaves_other_organizations_and_unexpired_points_alone()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var other = await s.H.AddOrganizationAsync();
        await s.SellAsync("R-1");
        s.H.Clock.Advance(TimeSpan.FromDays(10));

        var notDue = await s.H.Expiry.ExpireDueLotsAsync(s.H.Organization.Id, default);
        s.H.Clock.Advance(TimeSpan.FromDays(100));
        var foreign = await s.H.Expiry.ExpireDueLotsAsync(other.Id, default);

        notDue.Points.Should().Be(0);
        foreign.Points.Should().Be(0);
        (await s.H.Context.Set<PointLot>().SingleAsync()).Status.Should().Be(PointLotStatus.Active);
    }

    [Fact]
    public async Task Reminders_go_out_once_for_lots_about_to_expire()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await s.SellAsync("R-1");

        var early = await s.H.Expiry.SendRemindersAsync(s.H.Organization.Id, default);
        s.H.Clock.Advance(TimeSpan.FromDays(85));
        var due = await s.H.Expiry.SendRemindersAsync(s.H.Organization.Id, default);
        var again = await s.H.Expiry.SendRemindersAsync(s.H.Organization.Id, default);

        early.Should().Be(new ReminderRunResult(0, 0));
        due.Should().Be(new ReminderRunResult(1, 1));
        again.Should().Be(new ReminderRunResult(0, 0));
        s.H.Context.Set<Notification>().Count(n => n.Type == NotificationType.ExpiryReminder).Should().Be(1);
        (await s.H.Context.Set<PointLot>().SingleAsync()).RemindedAt.Should().NotBeNull();
    }

    // Raffle periods and draw

    [Fact]
    public async Task Rolling_periods_opens_the_current_period_once_and_closes_ended_ones()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var first = await s.H.RafflePeriods.RollPeriodsAsync(s.H.Organization.Id, default);
        var again = await s.H.RafflePeriods.RollPeriodsAsync(s.H.Organization.Id, default);
        s.H.Clock.Advance(TimeSpan.FromDays(40));
        var next = await s.H.RafflePeriods.RollPeriodsAsync(s.H.Organization.Id, default);

        first.Closed.Should().Be(0);
        again.Current.Id.Should().Be(first.Current.Id);
        next.Closed.Should().Be(1);
        next.Current.Id.Should().NotBe(first.Current.Id);
        s.H.Context.Set<Raffle>().Count().Should().Be(2);
        (await s.H.Context.Set<Raffle>().SingleAsync(r => r.Id == first.Current.Id)).Status.Should().Be(RaffleStatus.Closed);
    }

    private static async Task<Raffle> ExpireIntoClosedRaffleAsync(Setup s)
    {
        await s.SellAsync("R-1");
        s.H.Clock.Advance(TimeSpan.FromDays(100));
        await s.H.Expiry.ExpireDueLotsAsync(s.H.Organization.Id, default);
        s.H.Clock.Advance(TimeSpan.FromDays(70));
        await s.H.RafflePeriods.RollPeriodsAsync(s.H.Organization.Id, default);
        return await s.H.Context.Set<RaffleContribution>().Select(c => c.RaffleId)
            .Join(s.H.Context.Set<Raffle>(), id => id, r => r.Id, (_, r) => r).AsNoTracking().SingleAsync();
    }

    [Fact]
    public async Task Drawing_pays_the_winner_the_prize_as_points_and_cannot_be_repeated()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var raffle = await ExpireIntoClosedRaffleAsync(s);
        var admin = s.H.RafflesAs(s.Owner.Id, UserRole.Owner);

        var drawn = await admin.DrawAsync(raffle.Id, default);
        var again = await CodeOfAsync(() => admin.DrawAsync(raffle.Id, default));

        drawn.Raffle.Status.Should().Be(RaffleStatus.Drawn);
        drawn.Raffle.Seed.Should().NotBeNullOrEmpty();
        drawn.Winners.Should().ContainSingle().Which.Winner.CustomerId.Should().Be(s.Member.CustomerId);
        (await s.LedgerSumAsync()).Should().Be(5000, "a $50 prize is 5,000 points at 100 points per dollar");
        s.H.Context.Set<Notification>().Count(n => n.Type == NotificationType.RaffleWin).Should().Be(1);
        again.Code.Should().Be(ErrorCodes.RaffleAlreadyDrawn);
        (await s.H.Context.Set<AuditEvent>().SingleAsync(a => a.Action == "loyalty.raffle.draw")).EntityId.Should().Be(raffle.Id);
    }

    [Fact]
    public async Task A_period_that_has_not_ended_cannot_be_drawn_and_a_suspended_member_cannot_win()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var open = (await s.H.RafflePeriods.RollPeriodsAsync(s.H.Organization.Id, default)).Current;
        var admin = s.H.RafflesAs(s.Owner.Id, UserRole.Owner);
        var notReady = await CodeOfAsync(() => admin.DrawAsync(open.Id, default));

        var raffle = await ExpireIntoClosedRaffleAsync(s);
        var member = await s.H.Context.Set<LoyaltyMember>().SingleAsync();
        member.Status = CustomerStatus.Suspended;
        await s.H.Context.SaveChangesAsync();
        s.H.Context.ChangeTracker.Clear();
        var drawn = await admin.DrawAsync(raffle.Id, default);

        notReady.Code.Should().Be(ErrorCodes.RaffleNotReady);
        drawn.Winners.Should().BeEmpty();
        drawn.Raffle.Status.Should().Be(RaffleStatus.Drawn);
    }

    [Fact]
    public async Task Raffle_lists_show_the_pool_and_participants_to_owners_only()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var raffle = await ExpireIntoClosedRaffleAsync(s);
        var manager = await s.H.AddStaffAsync(UserRole.Manager, s.Store.Id);

        var list = await s.H.RafflesAs(s.Owner.Id, UserRole.Owner).ListAsync(default);
        var entries = await s.H.RafflesAs(s.Owner.Id, UserRole.Owner).EntriesAsync(raffle.Id, default);
        var forbidden = await CodeOfAsync(() => s.H.RafflesAs(manager.Id, UserRole.Manager).ListAsync(default));

        list.Should().Contain(r => r.Raffle.Id == raffle.Id && r.Participants == 1 && r.Entries == 1);
        entries.Should().ContainSingle().Which.InDraw.Should().BeTrue();
        forbidden.Code.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task An_unknown_job_name_is_refused()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var unknown = await CodeOfAsync(() => s.H.Jobs.RunAsync(s.H.Organization.Id, "drop_everything", default));

        unknown.Code.Should().Be(ErrorCodes.NotFound);
    }

    // Promotions, catalog and geofence

    private static Task<StoreView> PilotAsync(Setup s) =>
        s.H.ProgramAdminAs(s.Owner.Id, UserRole.Owner).UpdateStoreProfileAsync(s.Store.Id, new StoreProfileInput("MAIN", null, true), default);

    private static PromotionInput Promo(Guid storeId, bool active = true) =>
        new("Free coffee", "With any fuel purchase", null, "MOD-1", LoyaltyHarness.Start.AddDays(-1), LoyaltyHarness.Start.AddDays(7), 5, active, [storeId]);

    [Fact]
    public async Task Promotions_run_only_at_pilot_stores_of_the_organization()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var promotions = s.H.PromotionsAs(s.Owner.Id, UserRole.Owner);
        var foreign = await s.H.AddStoreAsync((await s.H.AddOrganizationAsync()).Id, "Foreign");

        var notPilot = await CodeOfAsync(() => promotions.CreateAsync(Promo(s.Store.Id), default));
        await PilotAsync(s);
        var created = await promotions.CreateAsync(Promo(s.Store.Id), default);
        var elsewhere = await CodeOfAsync(() => promotions.CreateAsync(Promo(foreign.Id), default));
        var badDates = await CodeOfAsync(() => promotions.CreateAsync(Promo(s.Store.Id) with { EndsAt = LoyaltyHarness.Start.AddDays(-5) }, default));

        notPilot.Code.Should().Be(ErrorCodes.ValidationError);
        elsewhere.Code.Should().Be(ErrorCodes.NotFound);
        badDates.Code.Should().Be(ErrorCodes.ValidationError);
        created.Stores.Should().ContainSingle().Which.StoreId.Should().Be(s.Store.Id);
        (await promotions.ListAsync(default)).Should().ContainSingle();
    }

    [Fact]
    public async Task Updating_and_deactivating_a_promotion_changes_what_the_app_shows()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await PilotAsync(s);
        var promotions = s.H.PromotionsAs(s.Owner.Id, UserRole.Owner);
        var created = await promotions.CreateAsync(Promo(s.Store.Id), default);
        var shown = await s.H.Catalog.ListActivePromotionsAsync(s.H.Organization.Id, s.Store.Id, default);

        var updated = await promotions.UpdateAsync(created.Id, Promo(s.Store.Id) with { Title = "Two coffees", Priority = 9 }, default);
        await promotions.DeactivateAsync(created.Id, default);
        var hidden = await s.H.Catalog.ListActivePromotionsAsync(s.H.Organization.Id, null, default);

        shown.Should().ContainSingle();
        updated.Title.Should().Be("Two coffees");
        hidden.Should().BeEmpty();
        (await promotions.GetAsync(created.Id, default)).Active.Should().BeFalse();
        (await CodeOfAsync(() => promotions.GetAsync(Guid.NewGuid(), default))).Code.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_public_store_list_shows_active_stores_set_up_for_loyalty()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await s.H.AddStoreAsync(name: "Not set up");

        var before = await s.H.Catalog.ListStoresAsync(s.H.Organization.Id, default);
        await PilotAsync(s);
        var after = await s.H.Catalog.ListStoresAsync(s.H.Organization.Id, default);

        before.Should().BeEmpty();
        after.Should().ContainSingle().Which.Store.Code.Should().Be("MAIN");
    }

    [Fact]
    public async Task Arriving_at_a_store_pushes_one_promo_then_respects_the_cooldown_and_the_opt_in()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await PilotAsync(s);
        await s.H.PromotionsAs(s.Owner.Id, UserRole.Owner).CreateAsync(Promo(s.Store.Id), default);
        var stored = await s.H.Context.Set<LoyaltyMember>().SingleAsync();

        stored.PushOptIn = false;
        await s.H.Context.SaveChangesAsync();
        s.H.Context.ChangeTracker.Clear();
        var optedOut = await s.H.Catalog.HandleStoreEnterAsync(s.Member.CustomerId, s.Store.Id, default);

        var again = await s.H.Context.Set<LoyaltyMember>().SingleAsync();
        again.PushOptIn = true;
        await s.H.Context.SaveChangesAsync();
        s.H.Context.ChangeTracker.Clear();
        var first = await s.H.Catalog.HandleStoreEnterAsync(s.Member.CustomerId, s.Store.Id, default);
        var second = await s.H.Catalog.HandleStoreEnterAsync(s.Member.CustomerId, s.Store.Id, default);

        optedOut.Decision.Push.Should().BeFalse();
        first.Decision.Push.Should().BeTrue();
        first.Notification!.Type.Should().Be(NotificationType.Promo);
        first.Notification.Title.Should().Contain("Main Street");
        second.Decision.Push.Should().BeFalse();
        s.H.Context.Set<Notification>().Count(n => n.Type == NotificationType.Promo).Should().Be(1);
        (await CodeOfAsync(() => s.H.Catalog.HandleStoreEnterAsync(s.Member.CustomerId, Guid.NewGuid(), default))).Code.Should().Be(ErrorCodes.NotFound);
    }

    // Scheduler

    [Theory]
    [InlineData("expire_points", 7, 59, false)]
    [InlineData("expire_points", 8, 0, true)]
    [InlineData("close_raffle_periods", 8, 29, false)]
    [InlineData("close_raffle_periods", 8, 30, true)]
    [InlineData("send_expiry_reminders", 15, 59, false)]
    [InlineData("send_expiry_reminders", 16, 0, true)]
    [InlineData("unknown_job", 20, 0, false)]
    public void A_job_is_due_once_its_local_time_has_passed(string job, int utcHour, int utcMinute, bool expected)
    {
        var chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        var now = new DateTimeOffset(2026, 12, 1, utcHour, utcMinute, 0, TimeSpan.Zero);

        LoyaltyJobScheduler.IsDue(job, now, chicago, null).Should().Be(expected);
    }

    [Fact]
    public void A_job_that_ran_today_is_not_due_again_but_is_due_the_next_local_day()
    {
        var chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        var now = new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero);

        LoyaltyJobScheduler.IsDue("expire_points", now, chicago, new DateOnly(2026, 12, 1)).Should().BeFalse();
        LoyaltyJobScheduler.IsDue("expire_points", now, chicago, new DateOnly(2026, 11, 30)).Should().BeTrue();
    }

    [Fact]
    public async Task The_scheduler_runs_due_jobs_for_each_organization_once_a_day()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await s.SellAsync("R-1");
        var scheduler = s.H.Scheduler();

        var morning = await scheduler.RunDueJobsAsync(default);
        var repeat = await scheduler.RunDueJobsAsync(default);
        s.H.Clock.Advance(TimeSpan.FromHours(8));
        var afternoon = await scheduler.RunDueJobsAsync(default);

        morning.Should().Be(2, "at 09:00 local the 02:00 and 02:30 jobs are due, the 10:00 one is not");
        repeat.Should().Be(0);
        afternoon.Should().Be(1, "the reminder job is due after 10:00");
        s.H.Context.Set<Raffle>().Should().ContainSingle("the raffle job opened the current period");
    }

    [Fact]
    public async Task The_scheduler_without_members_has_nothing_to_run()
    {
        using var h = new LoyaltyHarness();

        (await h.Scheduler().RunDueJobsAsync(default)).Should().Be(0);
    }
}
