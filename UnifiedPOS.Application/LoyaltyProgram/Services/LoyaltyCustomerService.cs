using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>What customers see about themselves: profile, wallet, activity, raffle and inbox.</summary>
public sealed class LoyaltyCustomerService(
    IUnitOfWork uow,
    LoyaltyLedgerService ledger,
    LoyaltySettingsService settingsService,
    TimeProvider clock,
    ILogger<LoyaltyCustomerService> logger) : ILoyaltyCustomerService
{
    public const int MaxPageSize = 100;

    /// <summary>How many drawn periods the app lists winners for.</summary>
    public const int RecentDrawsShown = 3;
    public const int MaxPushTokenLength = 200;

    public async Task<LoyaltyMember> GetAsync(Guid customerId, CancellationToken ct) =>
        await uow.LoyaltyMemberRepository.FindMemberAsync(m => m.CustomerId == customerId, ct, tracked: false)
            ?? throw new DomainError(ErrorCodes.CustomerNotFound, "Customer not found.");

    public async Task<LoyaltyMember> UpdateProfileAsync(Guid customerId, ProfileUpdate update, CancellationToken ct)
    {
        var member = await uow.ExecuteAsync(async () =>
        {
            var current = await uow.LoyaltyMemberRepository.FindMemberAsync(m => m.CustomerId == customerId, ct)
                ?? throw new DomainError(ErrorCodes.CustomerNotFound, "Customer not found.");
            if (update.FirstName is not null)
            {
                current.FirstName = CleanName(update.FirstName);
            }
            if (update.LastName is not null)
            {
                current.LastName = CleanName(update.LastName);
            }
            if (update.PushToken is not null)
            {
                current.PushToken = string.IsNullOrWhiteSpace(update.PushToken) ? null : update.PushToken.Trim();
            }
            // BR-R06: separate opt-ins; the app works without either.
            current.PushOptIn = update.PushOptIn ?? current.PushOptIn;
            current.LocationOptIn = update.LocationOptIn ?? current.LocationOptIn;
            return current;
        }, ct);

        logger.LogInformation("Customer {CustomerId} updated their profile: push opt-in {PushOptIn}, location opt-in {LocationOptIn}",
            customerId, member.PushOptIn, member.LocationOptIn);
        return member;
    }

    /// <summary>Spendable points, their dollar value, and the points that expire first.</summary>
    public async Task<Wallet> GetWalletAsync(Guid customerId, CancellationToken ct)
    {
        var member = await GetAsync(customerId, ct);
        var settings = await settingsService.GetAsync(member.OrganizationId, ct);

        var lots = await ledger.GetSpendableLotsAsync(customerId, ct, tracked: false);
        var balance = lots.Sum(l => l.PointsRemaining);
        NextExpiry? next = null;
        if (lots.Count > 0)
        {
            var byDate = lots.GroupBy(l => ExpiryCalculator.LocalDate(l.ExpiresAt, settings.TimeZone)).MinBy(g => g.Key)!;
            next = new NextExpiry(byDate.Sum(l => l.PointsRemaining), byDate.Key);
        }
        return new Wallet(balance, RedemptionCalculator.ValueCents(balance, settings), member.MemberCode, next);
    }

    /// <summary>
    /// The customer's points history, newest first. Entries written together for one event (a redemption spread
    /// over several earn dates, a void) are shown as one line.
    /// </summary>
    public async Task<Page<ActivityItem>> GetActivityAsync(Guid customerId, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = ClampPage(page, pageSize);
        var rows = await uow.LoyaltyPointsRepository.PageActivityAsync(customerId, (page - 1) * pageSize, pageSize + 1, ct);

        var transactionIds = rows.Where(r => r.TransactionId != null).Select(r => r.TransactionId!.Value).Distinct().ToList();
        var storeNames = await uow.LoyaltyPointsRepository.StoreNamesByTransactionAsync(transactionIds, ct);

        var items = rows.Take(pageSize).Select(r =>
        {
            var store = r.TransactionId is { } id ? storeNames.GetValueOrDefault(id) : null;
            var key = r.RefundExceptionId ?? r.TransactionId ?? r.RaffleId ?? r.Own;
            return new ActivityItem(
                $"{EnumNames.ToText(r.EntryType)}:{key:N}:{(r.Credit ? "+" : "-")}",
                r.EntryType, r.Points, Describe(r.EntryType, r.Credit, r.RefundExceptionId != null, store), store, r.At);
        }).ToList();
        return new Page<ActivityItem>(items, page, pageSize, rows.Count > pageSize);
    }

    /// <summary>The current raffle period, periods waiting for their draw, and past wins, with this customer's entries.</summary>
    public async Task<RaffleOverview> GetRaffleAsync(Guid customerId, CancellationToken ct)
    {
        var member = await GetAsync(customerId, ct);
        var settings = await settingsService.GetAsync(member.OrganizationId, ct);
        var today = ExpiryCalculator.LocalDate(clock.GetUtcNow(), settings.TimeZone);

        var expiredByRaffle = await uow.LoyaltyProgramRepository.ExpiredPointsByRaffleAsync(customerId, ct);
        var raffles = await uow.LoyaltyProgramRepository.ListRafflesForOverviewAsync(member.OrganizationId, today, expiredByRaffle.Keys.ToList(), ct);

        RafflePeriodView View(Raffle raffle)
        {
            var points = expiredByRaffle.GetValueOrDefault(raffle.Id);
            return new RafflePeriodView(raffle, points, RaffleCalculator.Entries(points, raffle.PointsPerEntry));
        }

        var current = raffles.FirstOrDefault(r => r.PeriodStart <= today && r.PeriodEnd >= today);
        var awaiting = raffles.Where(r => r != current && r.PeriodEnd < today).Select(View).ToList();
        var wins = await uow.LoyaltyProgramRepository.ListWinsAsync(customerId, ct);
        var recent = await uow.LoyaltyProgramRepository.ListRecentWinnersAsync(member.OrganizationId, RecentDrawsShown, ct);

        return new RaffleOverview(
            current is null ? null : View(current),
            awaiting,
            wins.Select(w => new RaffleWin(w.Raffle, w.Winner, w.Points)).ToList(),
            recent.Select(x => new RecentWinner(
                x.RaffleId, x.PeriodStart, x.PeriodEnd, RaffleWinnerName.Public(x.FirstName, x.LastName), x.PrizeCents, x.DrawnAt)).ToList(),
            current?.PointsPerEntry ?? settings.RafflePointsPerEntry);
    }

    public async Task<NotificationPage> GetNotificationsAsync(Guid customerId, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = ClampPage(page, pageSize);
        var rows = await uow.LoyaltyMemberRepository.ListNotificationsAsync(customerId, (page - 1) * pageSize, pageSize + 1, ct);
        var unread = await uow.LoyaltyMemberRepository.CountUnreadNotificationsAsync(customerId, ct);
        return new NotificationPage(new Page<Notification>(rows.Take(pageSize).ToList(), page, pageSize, rows.Count > pageSize), unread);
    }

    public Task<Notification> MarkNotificationReadAsync(Guid customerId, Guid notificationId, CancellationToken ct) =>
        uow.ExecuteAsync(async () =>
        {
            var notification = await uow.LoyaltyMemberRepository.FindNotificationAsync(notificationId, customerId, ct)
                ?? throw new DomainError(ErrorCodes.NotFound, "Message not found.");
            notification.ReadAt ??= clock.GetUtcNow();
            return notification;
        }, ct);

    public static (int Page, int PageSize) ClampPage(int page, int pageSize) =>
        (Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize));

    private static string? CleanName(string name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    // Customer wording: "points", never "ledger", "lot" or "batch".
    private static string Describe(LedgerEntryType type, bool credit, bool refund, string? store) => type switch
    {
        LedgerEntryType.Earn => store is null ? "Points earned" : $"Earned at {store}",
        LedgerEntryType.Redeem => store is null ? "Points used" : $"Used at {store}",
        LedgerEntryType.Expire => "Points expired",
        LedgerEntryType.Adjust => credit ? "Points added" : "Points removed",
        LedgerEntryType.RafflePrize => "Raffle prize",
        LedgerEntryType.Reversal => (credit, refund) switch
        {
            (true, true) => "Points returned after a refund",
            (false, true) => "Points taken back after a refund",
            (true, false) => "Points returned: sale cancelled",
            (false, false) => "Points taken back: sale cancelled",
        },
        _ => "Points",
    };
}
