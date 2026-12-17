using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>What the customer app shows before and after sign-in: stores, offers, and the push when a member arrives at a store.</summary>
public sealed class LoyaltyCatalogService(
    IUnitOfWork uow,
    LoyaltySettingsService settingsService,
    LoyaltyNotificationService notifications,
    TimeProvider clock,
    ILogger<LoyaltyCatalogService> logger) : ILoyaltyCatalogService
{
    public async Task<IReadOnlyList<StoreView>> ListStoresAsync(Guid organizationId, CancellationToken ct)
    {
        var settings = await settingsService.GetAsync(organizationId, ct);
        return (await uow.LoyaltyAdminRepository.ListStoresAsync(organizationId, ct))
            .Where(s => s.Active && s.Code is not null)
            .Select(s => new StoreView(s, s.GeofenceRadiusM ?? settings.GeofenceDefaultRadiusM))
            .ToList();
    }

    public async Task<IReadOnlyList<Promotion>> ListActivePromotionsAsync(Guid organizationId, Guid? storeId, CancellationToken ct) =>
        await uow.LoyaltyProgramRepository.ListPromotionsAsync(organizationId, clock.GetUtcNow(), storeId, ct);

    /// <summary>
    /// BR-M02: a member entered a store's geofence. Sends one promo push when every condition holds; otherwise the
    /// offer only shows in the app.
    /// </summary>
    public async Task<GeofenceResult> HandleStoreEnterAsync(Guid customerId, Guid storeId, CancellationToken ct)
    {
        var member = await uow.LoyaltyMemberRepository.FindMemberAsync(m => m.CustomerId == customerId, ct, tracked: false)
            ?? throw new DomainError(ErrorCodes.CustomerNotFound, "Customer not found.");
        var settings = await settingsService.GetAsync(member.OrganizationId, ct);
        var store = (await ListStoresAsync(member.OrganizationId, ct)).FirstOrDefault(s => s.Store.Id == storeId)
            ?? throw new DomainError(ErrorCodes.NotFound, "Store not found.");

        // Inside one serializable transaction, so two quick arrivals can't both pass the cooldown.
        var result = await uow.ExecuteAsync(async () =>
        {
            var now = clock.GetUtcNow();
            var promotions = await uow.LoyaltyProgramRepository.ListPromotionsAsync(member.OrganizationId, now, storeId, ct);
            var lastPush = await uow.LoyaltyProgramRepository.LastPromoPushAsync(customerId, ct);
            var decision = PromoPushRules.Decide(
                member.PushOptIn, promotions.Select(p => new PromoCandidate(p.Id, p.Priority, p.StartsAt)), lastPush, now, settings);

            Notification? notification = null;
            if (decision.Push)
            {
                var promotion = promotions.First(p => p.Id == decision.PromotionId);
                notification = notifications.Add(customerId, NotificationType.Promo, $"{promotion.Title} at {store.Store.Name}",
                    promotion.Description, new { promotion_id = promotion.Id, store_id = storeId });
            }
            logger.LogInformation(
                "Geofence enter by customer {CustomerId} at store {StoreId}: {Outcome}, promotion {PromotionId} " +
                "({ActivePromotions} active, last promo push {LastPush:O}, cooldown {CooldownHours}h)",
                customerId, storeId, decision.Outcome, decision.PromotionId, promotions.Count, lastPush, settings.PromoPushCooldownHours);
            return new GeofenceResult(decision, notification);
        }, ct);

        await notifications.PushPendingAsync(ct);
        return result;
    }
}
