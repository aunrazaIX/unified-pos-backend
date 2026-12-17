using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.LoyaltyProgram;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Tests.Loyalty;

public class LoyaltyRegisterServiceTests
{
    private const long CoffeeCents = 10_000;

    private static SaleInput Sale(Guid storeId, Guid? customerId, long unitPriceCents = CoffeeCents, int redeemPoints = 0, long discountCents = 0) =>
        new(storeId, customerId, [new SaleLineInput("COF", "Coffee", "snacks", 1, unitPriceCents)], discountCents, 0, redeemPoints);

    private static CommitSaleInput Commit(SaleInput sale, string posRef = "R-1") =>
        new(sale, posRef, TransactionSource.Realtime);

    private sealed record Setup(LoyaltyHarness H, Location Store, User Owner, LoyaltyMember Member)
    {
        public Application.LoyaltyProgram.Services.LoyaltyRegisterService AsOwner => H.RegisterAs(Owner.Id, UserRole.Owner);
    }

    private static async Task<Setup> SetupAsync()
    {
        var h = new LoyaltyHarness();
        var store = await h.AddStoreAsync();
        var owner = await h.AddStaffAsync(UserRole.Owner);
        var member = await h.AddMemberAsync();
        return new Setup(h, store, owner, member);
    }

    private static Task<int> LedgerSumAsync(LoyaltyHarness h, Guid customerId) =>
        h.Context.Set<LedgerEntry>().Where(e => e.CustomerId == customerId).SumAsync(e => e.Points);

    [Fact]
    public async Task A_member_sale_earns_points_in_one_lot_and_tells_the_member()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var quote = await s.AsOwner.QuoteAsync(Sale(s.Store.Id, s.Member.CustomerId), default);

        var result = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId)), default);

        quote.Amounts.PointsEarned.Should().BeGreaterThan(0);
        result.Replayed.Should().BeFalse();
        result.Transaction.PointsEarned.Should().Be(quote.Amounts.PointsEarned);
        result.Transaction.OrganizationId.Should().Be(s.H.Organization.Id);
        result.Transaction.CashierId.Should().Be(s.Owner.Id);
        result.Balance.Should().Be(quote.Amounts.PointsEarned);
        (await LedgerSumAsync(s.H, s.Member.CustomerId)).Should().Be(quote.Amounts.PointsEarned);
        s.H.Context.Set<PointLot>().Count(l => l.CustomerId == s.Member.CustomerId).Should().Be(1);
        var message = await s.H.Context.Set<Notification>().SingleAsync();
        message.Type.Should().Be(NotificationType.PointsEarned);
        message.Body.Should().Contain("Main Street");
    }

    [Fact]
    public async Task A_non_member_sale_earns_nothing_and_cannot_redeem()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var result = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, null)), default);
        var redeem = () => s.AsOwner.QuoteAsync(Sale(s.Store.Id, null, redeemPoints: 500), default);

        result.Transaction.PointsEarned.Should().Be(0);
        result.Balance.Should().BeNull();
        (await redeem.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task Redeeming_takes_points_and_earns_on_what_is_paid_in_money()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var first = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId), "R-1"), default);
        var settings = (await s.AsOwner.QuoteAsync(Sale(s.Store.Id, s.Member.CustomerId), default)).Redeem;
        var redeem = settings.MinPoints;

        var second = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId, redeemPoints: redeem), "R-2"), default);

        second.Transaction.PointsRedeemed.Should().Be(redeem);
        second.Transaction.PointsValueCents.Should().Be(redeem * 100L / settings.PointsPerDollar);
        second.Balance.Should().Be(first.Balance - redeem + second.Transaction.PointsEarned);
        (await LedgerSumAsync(s.H, s.Member.CustomerId)).Should().Be(second.Balance!.Value);
    }

    [Fact]
    public async Task Replaying_the_same_sale_changes_nothing_and_a_different_sale_under_the_reference_is_refused()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var first = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId)), default);

        var replay = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId)), default);
        var other = () => s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId, unitPriceCents: CoffeeCents + 1)), default);

        replay.Replayed.Should().BeTrue();
        replay.Transaction.Id.Should().Be(first.Transaction.Id);
        (await LedgerSumAsync(s.H, s.Member.CustomerId)).Should().Be(first.Transaction.PointsEarned);
        (await other.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.DuplicateTransaction);
    }

    [Fact]
    public async Task Voiding_takes_the_earned_points_back_and_cannot_be_repeated()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId)), default);

        var voided = await s.AsOwner.VoidAsync(sale.Transaction.Id, default);
        var again = () => s.AsOwner.VoidAsync(sale.Transaction.Id, default);

        voided.Transaction.Status.Should().Be(TransactionStatus.Voided);
        voided.PointsReversed.Should().Be(sale.Transaction.PointsEarned);
        voided.ShortfallPoints.Should().Be(0);
        voided.Balance.Should().Be(0);
        (await LedgerSumAsync(s.H, s.Member.CustomerId)).Should().Be(0);
        (await again.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.TransactionAlreadyVoided);
        (await s.H.Context.Set<AuditEvent>().SingleAsync()).Action.Should().Be("loyalty.transaction.void");
    }

    [Fact]
    public async Task Voiding_a_redemption_puts_the_points_back_into_their_lot()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId), "R-1"), default);
        var redeem = (await s.AsOwner.QuoteAsync(Sale(s.Store.Id, s.Member.CustomerId), default)).Redeem.MinPoints;
        var before = (await s.AsOwner.LookupAsync(null, s.Member.PhoneE164, default)).Balance;
        var sale = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId, redeemPoints: redeem), "R-2"), default);

        var voided = await s.AsOwner.VoidAsync(sale.Transaction.Id, default);

        voided.PointsRestored.Should().Be(redeem);
        voided.Balance.Should().Be(before);
        (await LedgerSumAsync(s.H, s.Member.CustomerId)).Should().Be(before);
    }

    [Fact]
    public async Task A_sale_with_a_refund_exception_cannot_be_voided()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var sale = await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId)), default);
        s.H.Context.Add(new RefundException
        {
            Id = Guid.NewGuid(), OrganizationId = s.H.Organization.Id, TransactionId = sale.Transaction.Id, RefundCents = 100,
            Note = "Damaged", LoggedBy = s.Owner.Id, LoggedAt = LoyaltyHarness.Start,
        });
        await s.H.Context.SaveChangesAsync();
        s.H.Context.ChangeTracker.Clear();

        var act = () => s.AsOwner.VoidAsync(sale.Transaction.Id, default);

        (await act.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task A_cashier_works_at_the_assigned_store_only()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var elsewhere = await s.H.AddStoreAsync(name: "Other Street");
        var cashier = await s.H.AddStaffAsync(UserRole.Cashier, s.Store.Id);
        var register = s.H.RegisterAs(cashier.Id, UserRole.Cashier);

        var own = await register.CommitAsync(Commit(Sale(s.Store.Id, null)), default);
        var foreign = () => register.CommitAsync(Commit(Sale(elsewhere.Id, null), "R-2"), default);

        own.Transaction.StoreId.Should().Be(s.Store.Id);
        (await foreign.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ForbiddenStore);
    }

    [Fact]
    public async Task A_store_of_another_organization_or_an_inactive_store_is_not_found()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var other = await s.H.AddOrganizationAsync();
        var foreignStore = await s.H.AddStoreAsync(other.Id, "Foreign");
        var closed = await s.H.AddStoreAsync(name: "Closed", active: false);

        var foreign = () => s.AsOwner.CommitAsync(Commit(Sale(foreignStore.Id, null)), default);
        var inactive = () => s.AsOwner.QuoteAsync(Sale(closed.Id, null), default);

        (await foreign.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.NotFound);
        (await inactive.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task A_member_of_another_organization_cannot_be_used_at_the_register()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var other = await s.H.AddOrganizationAsync();
        var stranger = await s.H.AddMemberAsync(other.Id, "+13465550199", "stranger@example.com");

        var act = () => s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, stranger.CustomerId)), default);

        (await act.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.CustomerNotFound);
    }

    [Fact]
    public async Task A_suspended_member_cannot_earn()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var stored = await s.H.Context.Set<LoyaltyMember>().SingleAsync();
        stored.Status = CustomerStatus.Suspended;
        await s.H.Context.SaveChangesAsync();
        s.H.Context.ChangeTracker.Clear();

        var act = () => s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId)), default);

        (await act.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.AccountSuspended);
    }

    [Fact]
    public async Task Lookup_finds_a_member_by_code_or_phone_inside_the_organization_only()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var other = await s.H.AddOrganizationAsync();
        await s.H.AddMemberAsync(other.Id, "+13465550199", "stranger@example.com");

        var byCode = await s.AsOwner.LookupAsync(s.Member.MemberCode, null, default);
        var byPhone = await s.AsOwner.LookupAsync(null, "(346) 555-0123", default);
        var foreign = () => s.AsOwner.LookupAsync(null, "+13465550199", default);
        var malformed = () => s.AsOwner.LookupAsync("not a code", null, default);

        byCode.Member.CustomerId.Should().Be(s.Member.CustomerId);
        byCode.DisplayName.Should().Be("Jane");
        byPhone.Member.CustomerId.Should().Be(s.Member.CustomerId);
        (await foreign.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.CustomerNotFound);
        (await malformed.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task A_batch_sale_that_arrives_voided_is_recorded_without_points()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var result = await s.AsOwner.CommitAsync(
            new CommitSaleInput(Sale(s.Store.Id, s.Member.CustomerId), "R-9", TransactionSource.Batch, Voided: true), default);

        result.Transaction.Status.Should().Be(TransactionStatus.Voided);
        result.Transaction.PointsEarned.Should().Be(0);
        (await LedgerSumAsync(s.H, s.Member.CustomerId)).Should().Be(0);
    }

    [Fact]
    public async Task Commit_rejects_a_missing_or_overlong_reference_and_bad_amounts()
    {
        var s = await SetupAsync();
        using var _ = s.H;

        var blank = () => s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, null), " "), default);
        var tooLong = () => s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, null), new string('x', 65)), default);
        var noLines = () => s.AsOwner.QuoteAsync(new SaleInput(s.Store.Id, null, [], 0, 0, 0), default);
        var bigDiscount = () => s.AsOwner.QuoteAsync(Sale(s.Store.Id, null, discountCents: CoffeeCents + 1), default);

        foreach (var act in new[] { blank, tooLong })
        {
            (await act.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ValidationError);
        }
        (await noLines.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ValidationError);
        (await bigDiscount.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public async Task The_store_list_shows_one_local_day_newest_first_with_first_names()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, s.Member.CustomerId), "R-1"), default);
        s.H.Clock.Advance(TimeSpan.FromMinutes(5));
        await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, null), "R-2"), default);
        s.H.Clock.Advance(TimeSpan.FromDays(2));
        await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, null), "R-3"), default);

        var firstDay = await s.AsOwner.ListForStoreAsync(s.Store.Id, DateOnly.FromDateTime(LoyaltyHarness.Start.UtcDateTime), default);
        var today = await s.AsOwner.ListForStoreAsync(s.Store.Id, null, default);

        firstDay.Select(x => x.Transaction.PosRef).Should().Equal("R-2", "R-1");
        firstDay.Select(x => x.CustomerName).Should().Equal(null, "Jane");
        today.Select(x => x.Transaction.PosRef).Should().Equal("R-3");
    }

    [Fact]
    public async Task The_store_list_defaults_to_the_cashiers_own_store_and_needs_a_store_for_an_owner()
    {
        var s = await SetupAsync();
        using var _ = s.H;
        var cashier = await s.H.AddStaffAsync(UserRole.Cashier, s.Store.Id);
        await s.AsOwner.CommitAsync(Commit(Sale(s.Store.Id, null)), default);

        var own = await s.H.RegisterAs(cashier.Id, UserRole.Cashier).ListForStoreAsync(null, null, default);
        var ownerWithoutStore = () => s.AsOwner.ListForStoreAsync(null, null, default);

        own.Should().ContainSingle();
        (await ownerWithoutStore.Should().ThrowAsync<DomainError>()).Which.Code.Should().Be(ErrorCodes.ValidationError);
    }
}
