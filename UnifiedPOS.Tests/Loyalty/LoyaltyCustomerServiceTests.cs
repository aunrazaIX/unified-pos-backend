using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using Transaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Tests.Loyalty;

public class LoyaltyCustomerServiceTests
{
    private static async Task<LoyaltyMember> MemberAsync(LoyaltyHarness h)
    {
        var input = new RegistrationInput("jane@example.com", "+13465550123", "Jane", "Doe");
        await h.Auth.StartRegistrationAsync(h.Organization.Id, input, default);
        return await h.Auth.VerifyRegistrationAsync(h.Organization.Id, input.Phone, h.Otp.LastCode!, default);
    }

    private static async Task AddLotAsync(LoyaltyHarness h, Guid customerId, int points, DateTimeOffset expiresAt, PointLotStatus status = PointLotStatus.Active)
    {
        h.Context.Add(new PointLot
        {
            Id = Guid.NewGuid(), CustomerId = customerId, Source = PointLotSource.Earn, PointsEarned = points,
            PointsRemaining = status == PointLotStatus.Active ? points : 0, EarnedAt = LoyaltyHarness.Start, ExpiresAt = expiresAt, Status = status,
        });
        await h.Context.SaveChangesAsync();
        h.Context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task BR_R05_a_new_member_has_no_points()
    {
        using var h = new LoyaltyHarness();
        var member = await MemberAsync(h);

        var wallet = await h.Customers.GetWalletAsync(member.CustomerId, default);

        wallet.Balance.Should().Be(0);
        wallet.NextExpiry.Should().BeNull();
        wallet.MemberCode.Should().Be(member.MemberCode);
    }

    [Fact]
    public async Task Wallet_counts_only_spendable_points_and_reports_the_next_expiry()
    {
        using var h = new LoyaltyHarness();
        var member = await MemberAsync(h);
        await AddLotAsync(h, member.CustomerId, 300, LoyaltyHarness.Start.AddDays(30));
        await AddLotAsync(h, member.CustomerId, 200, LoyaltyHarness.Start.AddDays(10));
        await AddLotAsync(h, member.CustomerId, 500, LoyaltyHarness.Start.AddDays(-1));
        await AddLotAsync(h, member.CustomerId, 400, LoyaltyHarness.Start.AddDays(5), PointLotStatus.Expired);

        var wallet = await h.Customers.GetWalletAsync(member.CustomerId, default);

        wallet.Balance.Should().Be(500, "points past their expiry date and expired lots can't be spent");
        wallet.NextExpiry!.Points.Should().Be(200);
        wallet.BalanceValueCents.Should().Be(500, "100 points are worth $1 by default");
    }

    [Fact]
    public async Task Another_customers_points_are_never_visible()
    {
        using var h = new LoyaltyHarness();
        var member = await MemberAsync(h);
        await AddLotAsync(h, Guid.NewGuid(), 999, LoyaltyHarness.Start.AddDays(30));

        (await h.Customers.GetWalletAsync(member.CustomerId, default)).Balance.Should().Be(0);
    }

    [Fact]
    public async Task BR_R06_profile_updates_change_only_what_is_sent()
    {
        using var h = new LoyaltyHarness();
        var member = await MemberAsync(h);

        var updated = await h.Customers.UpdateProfileAsync(member.CustomerId, new ProfileUpdate(null, "  ", true, null, " token "), default);

        updated.FirstName.Should().Be("Jane");
        updated.LastName.Should().BeNull("an empty name clears it");
        updated.PushOptIn.Should().BeTrue();
        updated.LocationOptIn.Should().BeFalse();
        updated.PushToken.Should().Be("token");
        (await h.Customers.GetAsync(member.CustomerId, default)).PushOptIn.Should().BeTrue();
    }

    [Fact]
    public async Task An_unknown_customer_is_not_found()
    {
        using var h = new LoyaltyHarness();

        var failure = await Assert.ThrowsAsync<DomainError>(() => h.Customers.GetAsync(Guid.NewGuid(), default));

        failure.Code.Should().Be(ErrorCodes.CustomerNotFound);
    }

    [Fact]
    public async Task Notifications_are_paged_newest_first_and_can_be_marked_read_by_their_owner_only()
    {
        using var h = new LoyaltyHarness();
        var member = await MemberAsync(h);
        for (var i = 0; i < 3; i++)
        {
            h.Context.Add(new Notification
            {
                CustomerId = member.CustomerId, Type = NotificationType.PointsEarned, Title = $"Message {i}", Body = "Body",
                CreatedAt = LoyaltyHarness.Start.AddMinutes(i),
            });
        }
        await h.Context.SaveChangesAsync();
        h.Context.ChangeTracker.Clear();

        var page = await h.Customers.GetNotificationsAsync(member.CustomerId, 1, 2, default);

        page.Page.Items.Select(n => n.Title).Should().Equal("Message 2", "Message 1");
        page.Page.HasMore.Should().BeTrue();
        page.UnreadCount.Should().Be(3);

        var read = await h.Customers.MarkNotificationReadAsync(member.CustomerId, page.Page.Items[0].Id, default);
        read.ReadAt.Should().Be(LoyaltyHarness.Start);
        (await h.Customers.GetNotificationsAsync(member.CustomerId, 1, 2, default)).UnreadCount.Should().Be(2);

        var stranger = await Assert.ThrowsAsync<DomainError>(() => h.Customers.MarkNotificationReadAsync(Guid.NewGuid(), page.Page.Items[1].Id, default));
        stranger.Code.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Activity_groups_the_entries_of_one_event_into_one_line_newest_first()
    {
        using var h = new LoyaltyHarness();
        var member = await MemberAsync(h);
        var store = new Location { OrganizationId = h.Organization.Id, Name = "Main Street", IsActive = true };
        var sale = new Transaction
        {
            Id = Guid.NewGuid(), OrganizationId = h.Organization.Id, StoreId = store.Id, PosRef = "R-1", CustomerId = member.CustomerId,
            Source = TransactionSource.Simulator, Status = TransactionStatus.Completed, OccurredAt = LoyaltyHarness.Start,
        };
        var lot = new PointLot
        {
            Id = Guid.NewGuid(), CustomerId = member.CustomerId, Source = PointLotSource.Earn, PointsEarned = 500, PointsRemaining = 0,
            EarnedAt = LoyaltyHarness.Start, ExpiresAt = LoyaltyHarness.Start.AddDays(90), Status = PointLotStatus.Depleted,
        };
        LedgerEntry Entry(LedgerEntryType type, int points, DateTimeOffset at, Guid? transactionId) => new()
        {
            Id = Guid.NewGuid(), CustomerId = member.CustomerId, EntryType = type, Points = points, LotId = lot.Id, TransactionId = transactionId, CreatedAt = at,
        };
        h.Context.AddRange(store, sale, lot,
            Entry(LedgerEntryType.Earn, 500, LoyaltyHarness.Start, sale.Id),
            Entry(LedgerEntryType.Redeem, -200, LoyaltyHarness.Start.AddHours(1), sale.Id),
            Entry(LedgerEntryType.Redeem, -300, LoyaltyHarness.Start.AddHours(1), sale.Id),
            Entry(LedgerEntryType.Expire, -1, LoyaltyHarness.Start.AddDays(2), null));
        await h.Context.SaveChangesAsync();
        h.Context.ChangeTracker.Clear();

        var page = await h.Customers.GetActivityAsync(member.CustomerId, 1, 10, default);

        page.Items.Select(i => (i.Type, i.Points)).Should().Equal(
            (LedgerEntryType.Expire, -1), (LedgerEntryType.Redeem, -500), (LedgerEntryType.Earn, 500));
        page.Items[1].Description.Should().Be("Used at Main Street");
        page.Items[1].StoreName.Should().Be("Main Street");
        page.Items.Select(i => i.Id).Should().OnlyHaveUniqueItems();
        page.HasMore.Should().BeFalse();
    }

    [Fact]
    public void Page_size_is_capped()
    {
        LoyaltyCustomerService.ClampPage(0, 1000).Should().Be((1, 100));
        LoyaltyCustomerService.ClampPage(-3, 20).Should().Be((1, 20));
    }
}
