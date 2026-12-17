using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Manual refund exceptions: a manager logs for their store, an admin approves or rejects (BR-V02 to BR-V05).</summary>
public sealed class LoyaltyRefundService(
    IUnitOfWork uow,
    IRequestContext request,
    LoyaltyLedgerService ledger,
    LoyaltySettingsService settingsService,
    TimeProvider clock,
    ILogger<LoyaltyRefundService> logger) : LoyaltyServiceBase(uow, request), ILoyaltyRefundService
{
    public const int MaxNoteLength = 1000;

    /// <summary>Exceptions newest first, optionally by status and by the store of the sale. Managers see their own store's.</summary>
    public async Task<IReadOnlyList<RefundExceptionSummary>> ListAsync(RefundExceptionStatus? status, Guid? storeId, CancellationToken ct)
    {
        EnsureStaffRead();
        var store = await ScopedStoreIdAsync(storeId, ct);
        return await uow.LoyaltyAdminRepository.ListRefundExceptionsAsync(OrgId, status, store, ct);
    }

    /// <summary>Logs a refund on a member sale with the suggested point changes (BR-V03).</summary>
    public async Task<RefundExceptionSummary> LogAsync(Guid transactionId, long refundCents, string note, CancellationToken ct)
    {
        RequireManager();
        if (string.IsNullOrWhiteSpace(note) || note.Length > MaxNoteLength)
        {
            throw new DomainError(ErrorCodes.ValidationError, $"A note is required (at most {MaxNoteLength} characters).");
        }
        var found = await FindSaleAsync(transactionId, ct);
        await StoreAccessAsync(found.StoreId, ct);

        var summary = await uow.ExecuteAsync(async () =>
        {
            // Read inside the transaction, so a void or another refund on the same sale can't slip in between the checks.
            var sale = await FindMemberSaleAsync(transactionId, ct);

            // Partial refunds add up to at most the amount payable.
            var alreadyRefunded = await uow.LoyaltyAdminRepository.SumActiveRefundCentsAsync(transactionId, ct);
            if (alreadyRefunded + refundCents > sale.PayableBeforePointsCents)
            {
                throw new DomainError(ErrorCodes.ValidationError,
                    $"Refunds on this sale can't exceed {CustomerText.Money(sale.PayableBeforePointsCents)}.");
            }

            var suggestion = RefundCalculator.Suggest(sale.PointsEarned, sale.PointsRedeemed, refundCents, sale.PayableBeforePointsCents);
            var exception = new RefundException
            {
                Id = Guid.NewGuid(),
                OrganizationId = OrgId,
                TransactionId = transactionId,
                RefundCents = refundCents,
                Note = note.Trim(),
                Status = RefundExceptionStatus.Logged,
                SuggestedReversePoints = suggestion.ReversePoints,
                SuggestedRestorePoints = suggestion.RestorePoints,
                LoggedBy = ActorId,
                LoggedAt = clock.GetUtcNow(),
            };
            uow.LoyaltyAdminRepository.AddRefundException(exception);
            Audit("loyalty.refund.log", exception.Id, sale.StoreId,
                $"sale {transactionId}, {refundCents}c, suggested reverse {suggestion.ReversePoints}, restore {suggestion.RestorePoints}");
            return new RefundExceptionSummary(exception, sale.StoreId, sale.PosRef, sale.CustomerId!.Value);
        }, ct);

        logger.LogInformation(
            "Refund exception {RefundExceptionId} logged on sale {TransactionId}: {RefundCents}c, suggested reverse {Reverse}, restore {Restore}",
            summary.Exception.Id, transactionId, refundCents, summary.Exception.SuggestedReversePoints, summary.Exception.SuggestedRestorePoints);
        return summary;
    }

    /// <summary>
    /// Applies the point changes, using the admin's overrides where given. Restored points go into a new lot
    /// (BR-V04); then earned points are reversed, from the sale's own lot first. If the balance is too low the
    /// reversal takes what is there and records the shortfall (BR-V05).
    /// </summary>
    public async Task<RefundExceptionSummary> ApproveAsync(Guid refundExceptionId, int? reverseOverride, int? restoreOverride, CancellationToken ct)
    {
        EnsureAdmin();
        var settings = await settingsService.GetAsync(OrgId, ct);
        var approved = await uow.ExecuteAsync(async () =>
        {
            var exception = await FindLoggedAsync(refundExceptionId, ct);
            var sale = await FindMemberSaleAsync(exception.TransactionId, ct);
            var customerId = sale.CustomerId!.Value;
            var reverse = reverseOverride ?? exception.SuggestedReversePoints;
            var restore = restoreOverride ?? exception.SuggestedRestorePoints;
            await EnsureWithinSaleAsync(sale, reverse, restore, ct);

            var now = clock.GetUtcNow();
            var entry = new EntryContext(LedgerEntryType.Reversal, TransactionId: sale.Id,
                RefundExceptionId: exception.Id, Reason: "Refund approved", CreatedBy: ActorId);

            if (restore > 0)
            {
                var earliestRedeemedExpiry = await uow.LoyaltyAdminRepository.EarliestRedeemedExpiryAsync(sale.Id, ct);
                ledger.CreditNewLot(customerId, restore, PointLotSource.Restore, exception.Id,
                    RefundCalculator.RestoreExpiresAt(earliestRedeemedExpiry ?? now, now, settings.RefundRestoreMinDays, settings.TimeZone),
                    entry);
            }

            var earnLotId = await uow.LoyaltySalesRepository.FindEarnLotIdAsync(sale.Id, ct);
            var allocation = await ledger.DebitAsync(customerId, reverse, entry, earnLotId, ct);

            exception.FinalReversePoints = reverse;
            exception.FinalRestorePoints = restore;
            exception.ShortfallPoints = allocation.Shortfall;
            exception.Status = RefundExceptionStatus.Approved;
            exception.DecidedBy = ActorId;
            exception.DecidedAt = now;
            Audit("loyalty.refund.approve", exception.Id, sale.StoreId,
                $"restore {restore}, reverse {reverse} (suggested {exception.SuggestedRestorePoints}/{exception.SuggestedReversePoints}), " +
                $"reversed {allocation.Allocated}, shortfall {allocation.Shortfall}");
            logger.LogInformation(
                "Refund exception {RefundExceptionId} approved by user {UserId}: restore {Restore}, reverse {Reverse}, reversed {Reversed}, shortfall {Shortfall}",
                exception.Id, ActorId, restore, reverse, allocation.Allocated, allocation.Shortfall);
            return new RefundExceptionSummary(exception, sale.StoreId, sale.PosRef, customerId);
        }, ct);
        return approved;
    }

    public async Task<RefundExceptionSummary> RejectAsync(Guid refundExceptionId, CancellationToken ct)
    {
        EnsureAdmin();
        var rejected = await uow.ExecuteAsync(async () =>
        {
            var exception = await FindLoggedAsync(refundExceptionId, ct);
            exception.Status = RefundExceptionStatus.Rejected;
            exception.DecidedBy = ActorId;
            exception.DecidedAt = clock.GetUtcNow();
            var sale = await FindSaleAsync(exception.TransactionId, ct);
            Audit("loyalty.refund.reject", exception.Id, sale.StoreId);
            return new RefundExceptionSummary(exception, sale.StoreId, sale.PosRef, sale.CustomerId!.Value);
        }, ct);
        logger.LogInformation("Refund exception {RefundExceptionId} rejected by user {UserId}", refundExceptionId, ActorId);
        return rejected;
    }

    private async Task<LoyaltyTransaction> FindSaleAsync(Guid transactionId, CancellationToken ct) =>
        await uow.LoyaltySalesRepository.FindSaleAsync(t => t.Id == transactionId && t.OrganizationId == OrgId, ct, tracked: false)
            ?? throw new DomainError(ErrorCodes.NotFound, "Sale not found.");

    private async Task<LoyaltyTransaction> FindMemberSaleAsync(Guid transactionId, CancellationToken ct)
    {
        var sale = await FindSaleAsync(transactionId, ct);
        if (sale.Status == TransactionStatus.Voided)
        {
            throw new DomainError(ErrorCodes.TransactionAlreadyVoided, "This sale was voided.");
        }
        return sale.CustomerId is null
            ? throw new DomainError(ErrorCodes.ValidationError, "Refund exceptions are for member sales only.")
            : sale;
    }

    /// <summary>Loads the exception and checks it is still waiting for a decision.</summary>
    private async Task<RefundException> FindLoggedAsync(Guid refundExceptionId, CancellationToken ct)
    {
        var exception = await uow.LoyaltyAdminRepository.FindRefundExceptionAsync(OrgId, refundExceptionId, ct)
            ?? throw new DomainError(ErrorCodes.NotFound, "Refund exception not found.");
        return exception.Status == RefundExceptionStatus.Logged
            ? exception
            : throw new DomainError(ErrorCodes.ValidationError, "This refund exception has already been decided.");
    }

    // Across all approved refunds, a sale can't reverse more than it earned or restore more than it redeemed.
    private async Task EnsureWithinSaleAsync(LoyaltyTransaction sale, int reverse, int restore, CancellationToken ct)
    {
        if (reverse < 0 || restore < 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Point changes must not be negative.");
        }
        var approved = await uow.LoyaltyAdminRepository.SumApprovedRefundPointsAsync(sale.Id, ct);
        if (approved.Reversed + reverse > sale.PointsEarned || approved.Restored + restore > sale.PointsRedeemed)
        {
            throw new DomainError(ErrorCodes.ValidationError,
                $"This sale earned {sale.PointsEarned} and redeemed {sale.PointsRedeemed} points in total.");
        }
    }
}
