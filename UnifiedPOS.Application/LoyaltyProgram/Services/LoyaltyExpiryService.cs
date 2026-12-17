using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>The daily expiry and reminder jobs of one organization (BR-P02, BR-P03). Both are idempotent.</summary>
public sealed class LoyaltyExpiryService(
    IUnitOfWork uow,
    LoyaltyLedgerService ledger,
    LoyaltyRafflePeriodService raffles,
    LoyaltySettingsService settingsService,
    LoyaltyNotificationService notifications,
    TimeProvider clock,
    ILogger<LoyaltyExpiryService> logger)
{
    /// <summary>
    /// Job <c>expire_points</c>: expires every active lot past its expiry, credits the points to the raffle (BR-F02)
    /// and tells the customer. One database transaction per customer, so a failure leaves the others done.
    /// </summary>
    public async Task<ExpiryRunResult> ExpireDueLotsAsync(Guid organizationId, CancellationToken ct)
    {
        var settings = await settingsService.GetAsync(organizationId, ct);
        var now = clock.GetUtcNow();
        var customerIds = await uow.LoyaltyPointsRepository.ListCustomersWithDueLotsAsync(organizationId, now, ct);

        int lotCount = 0, pointCount = 0;
        foreach (var customerId in customerIds)
        {
            var (lots, points) = await uow.ExecuteAsync(async () =>
            {
                // Read again inside the transaction: a sale or another job run may have changed them.
                var due = await uow.LoyaltyPointsRepository.ListDueLotsAsync(customerId, now, ct);
                var expired = 0;
                Raffle? raffle = null;
                foreach (var lot in due)
                {
                    var lotPoints = ledger.ExpireLot(lot);
                    raffle = await raffles.AddContributionAsync(organizationId, lot, lotPoints, settings, ct);
                    expired += lotPoints;
                }
                if (expired > 0)
                {
                    notifications.Add(customerId, NotificationType.PointsExpired, $"{CustomerText.Points(expired)} expired",
                        $"They now count toward the raffle: every {CustomerText.Points(raffle!.PointsPerEntry)} that expire gives you one entry.",
                        new { points = expired });
                }
                return (due.Count, expired);
            }, ct);
            lotCount += lots;
            pointCount += points;
        }

        await notifications.PushPendingAsync(ct);
        logger.LogInformation("Expiry job for organization {OrganizationId} at {Now:O}: {Lots} lots, {Points} points expired for {Customers} customers",
            organizationId, now, lotCount, pointCount, customerIds.Count);
        return new ExpiryRunResult(customerIds.Count, lotCount, pointCount);
    }

    /// <summary>
    /// Job <c>send_expiry_reminders</c>: one message per customer for lots expiring within
    /// <c>expiry.reminder_days_before</c> days that haven't been reminded yet.
    /// </summary>
    public async Task<ReminderRunResult> SendRemindersAsync(Guid organizationId, CancellationToken ct)
    {
        var settings = await settingsService.GetAsync(organizationId, ct);
        var now = clock.GetUtcNow();
        var cutoff = ExpiryCalculator.ReminderCutoff(now, settings.ExpiryReminderDaysBefore, settings.TimeZone);

        var result = await uow.ExecuteAsync(async () =>
        {
            var lots = await uow.LoyaltyPointsRepository.ListReminderLotsAsync(organizationId, now, cutoff, ct);
            var byCustomer = lots.GroupBy(l => l.CustomerId).ToList();
            foreach (var group in byCustomer)
            {
                var points = group.Sum(l => l.PointsRemaining);
                var dates = group.Select(l => ExpiryCalculator.LocalDate(l.ExpiresAt, settings.TimeZone)).Distinct().Order().ToList();
                var when = dates.Count == 1 ? $"on {CustomerText.Date(dates[0])}" : $"by {CustomerText.Date(dates[^1])}";
                notifications.Add(group.Key, NotificationType.ExpiryReminder, "Your points expire soon",
                    $"{CustomerText.Points(points)} expire {when}. Use them on your next visit.",
                    new { points, expires_on = dates[0] });
                foreach (var lot in group)
                {
                    lot.RemindedAt = now;
                }
            }
            return new ReminderRunResult(byCustomer.Count, lots.Count);
        }, ct);

        await notifications.PushPendingAsync(ct);
        logger.LogInformation("Reminder job for organization {OrganizationId} at {Now:O}: {Customers} customers reminded about {Lots} lots expiring by {Cutoff:O}",
            organizationId, now, result.Customers, result.Lots, cutoff);
        return result;
    }
}
