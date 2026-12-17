using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    // Called inside the unit of work's serializable transaction. Bulk deletion also
    // permits completed historical records to be purged without weakening normal immutability guards.
    public async Task DeleteOrganizationDependentsAsync(Guid organizationId, CancellationToken ct)
    {
        if (fileStorage != null) await fileStorage.StageOrganizationDeletionAsync(organizationId, ct);
        var stores = context.Set<Location>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        var registers = context.Set<Register>().Where(x => stores.Contains(x.LocationId)).Select(x => x.Id);
        var users = context.Set<User>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        var drafts = context.Set<CheckoutDraft>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        var shifts = context.Set<Shift>().Where(x => registers.Contains(x.RegisterId)).Select(x => x.Id);
        var carts = context.Set<Cart>().Where(x => shifts.Contains(x.ShiftId)).Select(x => x.Id);
        var sales = context.Set<Sale>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        var refunds = context.Set<Refund>().Where(x => sales.Contains(x.SaleId)).Select(x => x.Id);
        var imageIds = await context.Set<StoreLocationImage>().Where(x => stores.Contains(x.StoreId)).Select(x => x.Id).ToArrayAsync(ct);

        await DeleteLoyaltyAsync(organizationId, ct);
        await context.Set<DiscountReference>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<DiscountConfigurationVersion>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<DiscountExclusionPolicyVersion>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<DiscountExclusionPolicy>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<CheckoutQuote>().Where(x => users.Contains(x.CashierId) || registers.Contains(x.RegisterId) || drafts.Contains(x.DraftId)).ExecuteDeleteAsync(ct);
        await context.Set<CheckoutDraftLine>().Where(x => drafts.Contains(x.CheckoutDraftId)).ExecuteDeleteAsync(ct);
        await context.Set<CheckoutTender>().Where(x => drafts.Contains(x.CheckoutDraftId)).ExecuteDeleteAsync(ct);
        var refundIds = context.Set<AlphaRefund>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        await context.Set<AlphaRefundLine>().Where(x => refundIds.Contains(x.RefundId)).ExecuteDeleteAsync(ct);
        await context.Set<AlphaRefund>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<RevenueTarget>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<RegisterOnlineInterval>().Where(x => stores.Contains(x.StoreId)).ExecuteDeleteAsync(ct);
        await context.Set<CheckoutDraftDiscount>().Where(x => drafts.Contains(x.CheckoutDraftId)).ExecuteDeleteAsync(ct);
        await context.Set<DiscountApproval>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<DiscountConfiguration>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<StockMovement>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<CheckoutDraft>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<CashMovement>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<CashShift>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        var dayCloses = context.Set<StoreDayClose>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        await context.Set<StoreDayCloseTotal>().Where(x => dayCloses.Contains(x.DayCloseId)).ExecuteDeleteAsync(ct);
        await context.Set<StoreDayClose>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<StoreReceiptCounter>().Where(x => stores.Contains(x.StoreId)).ExecuteDeleteAsync(ct);
        await context.Set<StoreProductPrice>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<RefundLine>().Where(x => refunds.Contains(x.RefundId)).ExecuteDeleteAsync(ct);
        await context.Set<Refund>().Where(x => sales.Contains(x.SaleId)).ExecuteDeleteAsync(ct);
        await context.Set<Payment>().Where(x => sales.Contains(x.SaleId)).ExecuteDeleteAsync(ct);
        await context.Set<SaleLine>().Where(x => sales.Contains(x.SaleId)).ExecuteDeleteAsync(ct);
        await context.Set<Sale>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<CartLine>().Where(x => carts.Contains(x.CartId)).ExecuteDeleteAsync(ct);
        await context.Set<Cart>().Where(x => shifts.Contains(x.ShiftId)).ExecuteDeleteAsync(ct);
        await context.Set<Shift>().Where(x => registers.Contains(x.RegisterId)).ExecuteDeleteAsync(ct);
        await context.Set<Session>().Where(x => users.Contains(x.UserId)).ExecuteDeleteAsync(ct);
        // References from surviving sessions must not keep a removed store/register alive.
        await context.Set<Session>().Where(x => (x.SelectedStoreId.HasValue && stores.Contains(x.SelectedStoreId.Value)) || (x.RegisterId.HasValue && registers.Contains(x.RegisterId.Value)))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SelectedStoreId, (Guid?)null).SetProperty(x => x.RegisterId, (Guid?)null).SetProperty(x => x.Revoked, true), ct);
        await context.Set<UserRegister>().Where(x => users.Contains(x.UserId) || registers.Contains(x.RegisterId)).ExecuteDeleteAsync(ct);
        await context.Set<UserLocation>().Where(x => users.Contains(x.UserId) || stores.Contains(x.LocationId)).ExecuteDeleteAsync(ct);
        await context.Set<StoreStock>().Where(x => stores.Contains(x.LocationId)).ExecuteDeleteAsync(ct);
        await context.Set<DayClose>().Where(x => stores.Contains(x.LocationId)).ExecuteDeleteAsync(ct);
        await context.Set<StoreLocationImage>().Where(x => stores.Contains(x.StoreId)).ExecuteDeleteAsync(ct);
        await context.Set<StoreImageFile>().Where(x => imageIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
        // Clear internal product links before deleting the catalog (self-referencing restrictive FKs).
        await context.Set<Product>().Where(x => x.OrganizationId == organizationId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ParentProductId, (Guid?)null).SetProperty(x => x.MergedIntoId, (Guid?)null), ct);
        await context.Set<Product>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<Category>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<Customer>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<User>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<Register>().Where(x => stores.Contains(x.LocationId)).ExecuteDeleteAsync(ct);
        await context.Set<Location>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<AuditEvent>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<Operation>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<OutboxMessage>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
    }
    // Loyalty rows reference customers, locations and users restrictively, so they go first, children before parents.
    private async Task DeleteLoyaltyAsync(Guid organizationId, CancellationToken ct)
    {
        var members = context.Set<LoyaltyMember>().Where(x => x.OrganizationId == organizationId).Select(x => x.CustomerId);
        var sales = context.Set<LoyaltyTransaction>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        var raffles = context.Set<Raffle>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        var promotions = context.Set<Promotion>().Where(x => x.OrganizationId == organizationId).Select(x => x.Id);
        await context.Set<LedgerEntry>().Where(x => members.Contains(x.CustomerId)).ExecuteDeleteAsync(ct);
        await context.Set<RaffleWinner>().Where(x => raffles.Contains(x.RaffleId)).ExecuteDeleteAsync(ct);
        await context.Set<RaffleContribution>().Where(x => raffles.Contains(x.RaffleId)).ExecuteDeleteAsync(ct);
        await context.Set<RefundException>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<TransactionLine>().Where(x => sales.Contains(x.TransactionId)).ExecuteDeleteAsync(ct);
        await context.Set<LoyaltyTransaction>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<Notification>().Where(x => members.Contains(x.CustomerId)).ExecuteDeleteAsync(ct);
        await context.Set<PointLot>().Where(x => members.Contains(x.CustomerId)).ExecuteDeleteAsync(ct);
        await context.Set<Raffle>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<PromotionStore>().Where(x => promotions.Contains(x.PromotionId)).ExecuteDeleteAsync(ct);
        await context.Set<Promotion>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<LoyaltyMember>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<LoyaltyStoreProfile>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<ProgramSetting>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
        await context.Set<OtpChallenge>().Where(x => x.OrganizationId == organizationId).ExecuteDeleteAsync(ct);
    }
}
