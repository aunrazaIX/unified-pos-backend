using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Mirrored Modisoft promotions (BR-M01 to BR-M04). Owners and admins only; promotions are deactivated, never deleted.</summary>
public sealed class LoyaltyPromotionAdminService(
    IUnitOfWork uow,
    IRequestContext request,
    ILogger<LoyaltyPromotionAdminService> logger) : LoyaltyServiceBase(uow, request), ILoyaltyPromotionAdminService
{
    /// <summary>All promotions, newest first, including inactive and past ones.</summary>
    public async Task<IReadOnlyList<Promotion>> ListAsync(CancellationToken ct)
    {
        EnsureAdminRead();
        return await uow.LoyaltyProgramRepository.ListPromotionsAsync(OrgId, null, null, ct);
    }

    public async Task<Promotion> GetAsync(Guid promotionId, CancellationToken ct)
    {
        EnsureAdminRead();
        return await uow.LoyaltyProgramRepository.FindPromotionAsync(OrgId, promotionId, ct, tracked: false)
            ?? throw new DomainError(ErrorCodes.NotFound, "Promotion not found.");
    }

    public async Task<Promotion> CreateAsync(PromotionInput input, CancellationToken ct)
    {
        EnsureAdmin();
        await ValidateAsync(input, ct);
        var promotion = await uow.ExecuteAsync(() =>
        {
            var created = new Promotion { Id = Guid.NewGuid(), OrganizationId = OrgId, Title = "", Description = "" };
            Apply(created, input);
            uow.LoyaltyProgramRepository.AddPromotion(created);
            Audit("loyalty.promotion.create", created.Id, reason: created.Title);
            return Task.FromResult(created);
        }, ct);
        logger.LogInformation("Promotion {PromotionId} created by user {UserId} for {StoreCount} stores", promotion.Id, ActorId, input.StoreIds.Distinct().Count());
        return promotion;
    }

    public async Task<Promotion> UpdateAsync(Guid promotionId, PromotionInput input, CancellationToken ct)
    {
        EnsureAdmin();
        await ValidateAsync(input, ct);
        var promotion = await uow.ExecuteAsync(async () =>
        {
            var existing = await uow.LoyaltyProgramRepository.FindPromotionAsync(OrgId, promotionId, ct)
                ?? throw new DomainError(ErrorCodes.NotFound, "Promotion not found.");
            Apply(existing, input);
            Audit("loyalty.promotion.update", existing.Id, reason: $"{existing.Title}, active {existing.Active}");
            return existing;
        }, ct);
        logger.LogInformation("Promotion {PromotionId} updated by user {UserId}: active {Active}", promotionId, ActorId, promotion.Active);
        return promotion;
    }

    /// <summary>Promo messages refer to promotions, so "delete" deactivates.</summary>
    public async Task DeactivateAsync(Guid promotionId, CancellationToken ct)
    {
        EnsureAdmin();
        await uow.ExecuteAsync(async () =>
        {
            var existing = await uow.LoyaltyProgramRepository.FindPromotionAsync(OrgId, promotionId, ct)
                ?? throw new DomainError(ErrorCodes.NotFound, "Promotion not found.");
            existing.Active = false;
            Audit("loyalty.promotion.deactivate", existing.Id, reason: existing.Title);
            return true;
        }, ct);
        logger.LogInformation("Promotion {PromotionId} deactivated by user {UserId}", promotionId, ActorId);
    }

    private async Task ValidateAsync(PromotionInput input, CancellationToken ct)
    {
        if (input.EndsAt <= input.StartsAt)
        {
            throw new DomainError(ErrorCodes.ValidationError, "The end must be after the start.");
        }
        var storeIds = input.StoreIds.Distinct().ToList();
        if (storeIds.Count == 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Choose at least one store.");
        }
        var stores = await uow.LoyaltyAdminRepository.ListStoresByIdsAsync(OrgId, storeIds, ct);
        if (stores.Count != storeIds.Count)
        {
            throw new DomainError(ErrorCodes.NotFound, "Store not found.");
        }
        // BR-M04: pilot promotions run only at pilot stores.
        if (stores.FirstOrDefault(s => !s.IsPilot) is { } notPilot)
        {
            throw new DomainError(ErrorCodes.ValidationError, $"Store {notPilot.Code ?? notPilot.Name} is not a pilot store.");
        }
    }

    private static void Apply(Promotion promotion, PromotionInput input)
    {
        promotion.Title = input.Title.Trim();
        promotion.Description = input.Description.Trim();
        promotion.ImageUrl = string.IsNullOrWhiteSpace(input.ImageUrl) ? null : input.ImageUrl.Trim();
        promotion.ModisoftPromoRef = string.IsNullOrWhiteSpace(input.ModisoftPromoRef) ? null : input.ModisoftPromoRef.Trim();
        promotion.StartsAt = input.StartsAt.ToUniversalTime();
        promotion.EndsAt = input.EndsAt.ToUniversalTime();
        promotion.Priority = input.Priority;
        promotion.Active = input.Active;

        var wanted = input.StoreIds.Distinct().ToHashSet();
        promotion.Stores.RemoveAll(s => !wanted.Contains(s.StoreId));
        foreach (var storeId in wanted.Where(id => promotion.Stores.All(s => s.StoreId != id)))
        {
            promotion.Stores.Add(new PromotionStore { PromotionId = promotion.Id, StoreId = storeId });
        }
    }
}
