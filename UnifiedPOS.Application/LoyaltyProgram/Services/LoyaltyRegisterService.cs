using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using UnifiedPOS.Domain.Loyalty.Settings;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// POS sales for the loyalty program: quote, commit (redeem + earn in one DB transaction, BR-E07) and void (BR-V01).
/// Store access follows the POS rules: owners and admins any store of the organization, managers their selected
/// store, cashiers their assigned store.
/// </summary>
public sealed class LoyaltyRegisterService(
    IUnitOfWork uow,
    IRequestContext request,
    LoyaltyLedgerService ledger,
    LoyaltySettingsService settingsService,
    LoyaltyNotificationService notifications,
    TimeProvider clock,
    ILogger<LoyaltyRegisterService> logger) : LoyaltyServiceBase(uow, request), ILoyaltyRegisterService
{
    public const int MaxPosRefLength = 64;
    private const string MemberFallbackName = "Member";

    /// <summary>Finds a member by scanned or typed member code, or by phone (BR-I01, BR-I02).</summary>
    public async Task<MemberLookup> LookupAsync(string? memberCode, string? phone, CancellationToken ct)
    {
        var byCode = !string.IsNullOrWhiteSpace(memberCode);
        LoyaltyMember? member;
        if (byCode)
        {
            var code = MemberCode.Normalize(memberCode)
                ?? throw new DomainError(ErrorCodes.ValidationError, "That is not a valid member code.");
            member = await uow.LoyaltyMemberRepository.FindMemberAsync(m => m.OrganizationId == OrgId && m.MemberCode == code, ct, tracked: false);
        }
        else
        {
            var phoneE164 = Phones.ToE164(phone)
                ?? throw new DomainError(ErrorCodes.ValidationError, "Enter a valid phone number.");
            member = await uow.LoyaltyMemberRepository.FindMemberAsync(m => m.OrganizationId == OrgId && m.PhoneE164 == phoneE164, ct, tracked: false);
        }

        logger.LogInformation("Member lookup by {Method} in organization {OrganizationId}: {Result}",
            byCode ? "member code" : "phone", OrgId, member?.CustomerId.ToString() ?? "not found");
        if (member is null)
        {
            throw new DomainError(ErrorCodes.CustomerNotFound, "No member found.");
        }
        var balance = await ledger.GetSpendablePointsAsync(member.CustomerId, ct);
        return new MemberLookup(member, member.FirstName ?? MemberFallbackName, balance);
    }

    /// <summary>Totals, capped redemption and points to earn. Writes nothing.</summary>
    public async Task<SaleQuote> QuoteAsync(SaleInput input, CancellationToken ct)
    {
        await ActiveStoreAsync(input.StoreId, ct);
        var settings = await settingsService.GetAsync(OrgId, ct);
        return await QuoteCoreAsync(input, voided: false, settings, ct);
    }

    /// <summary>
    /// Records the sale with its redemption and earned points atomically. Idempotent on <c>(store, pos_ref)</c>:
    /// replaying the same sale returns the original; a different sale under the same reference is
    /// <c>DUPLICATE_TRANSACTION</c>.
    /// </summary>
    public async Task<SaleResult> CommitAsync(CommitSaleInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.PosRef) || input.PosRef.Length > MaxPosRefLength)
        {
            throw new DomainError(ErrorCodes.ValidationError, $"pos_ref is required (at most {MaxPosRefLength} characters).");
        }

        var store = await ActiveStoreAsync(input.Sale.StoreId, ct);
        var settings = await settingsService.GetAsync(OrgId, ct);
        SaleResult result;
        try
        {
            result = await uow.ExecuteAsync(() => CommitCoreAsync(input, store, settings, ct), ct);
        }
        catch (Exception failure) when (uow.LoyaltySalesRepository.IsDuplicateSaleReference(failure))
        {
            // Another register committed the same reference first.
            throw new DomainError(ErrorCodes.DuplicateTransaction, $"Sale {input.PosRef} was already recorded at this store.");
        }

        if (!result.Replayed)
        {
            await notifications.PushPendingAsync(ct);
            var sale = result.Transaction;
            logger.LogInformation(
                "Sale {TransactionId} at store {StoreId} ({PosRef}): customer {CustomerId}, eligible {EligibleCents}c, " +
                "redeemed {PointsRedeemed}, earned {PointsEarned} at {PointsPerDollar}/$, status {Status}",
                sale.Id, sale.StoreId, sale.PosRef, sale.CustomerId, sale.EligibleCents,
                sale.PointsRedeemed, sale.PointsEarned, settings.EarnPointsPerDollar, sale.Status);
        }
        return result;
    }

    /// <summary>
    /// BR-V01: puts the redeemed points back (into their original lots while those are still valid, otherwise into a
    /// new lot per BR-V04), then reverses the earned points, taking from the sale's own lot first. A reversal larger
    /// than the balance takes what is there (BR-V05) and reports the shortfall.
    /// </summary>
    public async Task<VoidResult> VoidAsync(Guid transactionId, CancellationToken ct)
    {
        var found = await uow.LoyaltySalesRepository.FindSaleAsync(t => t.Id == transactionId && t.OrganizationId == OrgId, ct, tracked: false)
            ?? throw new DomainError(ErrorCodes.NotFound, "Sale not found.");
        await StoreAccessAsync(found.StoreId, ct);
        var settings = await settingsService.GetAsync(OrgId, ct);

        var result = await uow.ExecuteAsync(() => VoidCoreAsync(transactionId, settings, ct), ct);

        int? balance = result.Transaction.CustomerId is { } customerId
            ? await ledger.GetSpendablePointsAsync(customerId, ct)
            : null;
        logger.LogInformation(
            "Sale {TransactionId} voided by user {UserId}: restored {Restored}, reversed {Reversed}, shortfall {Shortfall}",
            transactionId, ActorId, result.PointsRestored, result.PointsReversed, result.ShortfallPoints);
        return result with { Balance = balance };
    }

    /// <summary>A store's sales on one local date (<c>program.timezone</c>; today if omitted), newest first.</summary>
    public async Task<IReadOnlyList<SaleSummary>> ListForStoreAsync(Guid? storeId, DateOnly? localDate, CancellationToken ct)
    {
        var store = await StoreAccessAsync(storeId ?? await OwnStoreIdAsync(ct), ct);
        var settings = await settingsService.GetAsync(OrgId, ct);
        var date = localDate ?? ExpiryCalculator.LocalDate(clock.GetUtcNow(), settings.TimeZone);
        var start = ExpiryCalculator.StartOfLocalDay(date, settings.TimeZone);
        var end = ExpiryCalculator.StartOfLocalDay(date.AddDays(1), settings.TimeZone);

        var sales = await uow.LoyaltySalesRepository.ListSalesAsync(store.Id, start, end, ct);
        var customerIds = sales.Where(t => t.CustomerId != null).Select(t => t.CustomerId!.Value).Distinct().ToList();
        var names = (await uow.LoyaltyMemberRepository.ListMembersAsync(customerIds, ct))
            .ToDictionary(m => m.CustomerId, m => m.FirstName ?? MemberFallbackName);
        return sales
            .Select(t => new SaleSummary(t, t.CustomerId is { } id ? names.GetValueOrDefault(id, MemberFallbackName) : null))
            .ToList();
    }

    private async Task<SaleResult> CommitCoreAsync(CommitSaleInput input, Location store, ProgramSettingsSnapshot settings, CancellationToken ct)
    {
        var sale = input.Sale;
        var existing = await uow.LoyaltySalesRepository.FindSaleAsync(t => t.StoreId == sale.StoreId && t.PosRef == input.PosRef, ct, tracked: false);
        if (existing is not null)
        {
            return await ReplayAsync(existing, input, ct);
        }

        // Quoted inside the serializable transaction, so the balance can't change between the check and the debit.
        var quote = await QuoteCoreAsync(sale, input.Voided, settings, ct);
        var amounts = quote.Amounts;
        var now = clock.GetUtcNow();
        var occurredAt = input.OccurredAt ?? now;

        var transaction = new LoyaltyTransaction
        {
            Id = Guid.NewGuid(),
            OrganizationId = OrgId,
            StoreId = sale.StoreId,
            PosRef = input.PosRef,
            CustomerId = sale.CustomerId,
            Source = input.Source,
            GrossCents = amounts.GrossCents,
            DiscountCents = amounts.DiscountCents,
            TaxCents = amounts.TaxCents,
            PointsRedeemed = quote.Redemption.PointsApplied,
            PointsValueCents = amounts.PointsValueCents,
            NetPaidCents = amounts.NetPaidCents,
            EligibleCents = amounts.EligibleCents,
            PointsEarned = amounts.PointsEarned,
            Status = input.Voided ? TransactionStatus.Voided : TransactionStatus.Completed,
            OccurredAt = occurredAt,
            CashierId = ActorId,
            VoidedAt = input.Voided ? now : null,
            Lines = sale.Lines.Select(l => new TransactionLine
            {
                Id = Guid.NewGuid(),
                Sku = l.Sku,
                Description = l.Description,
                Category = l.Category,
                Qty = l.Qty,
                UnitPriceCents = l.UnitPriceCents,
                LineTotalCents = EarnCalculator.LineTotalCents(l.Qty, l.UnitPriceCents),
            }).ToList(),
        };
        uow.LoyaltySalesRepository.AddSale(transaction);

        int? balance = null;
        if (sale.CustomerId is { } customerId)
        {
            if (transaction.PointsRedeemed > 0)
            {
                // BR-X05: soonest expiry first, one REDEEM entry per lot.
                var allocation = await ledger.DebitAsync(customerId, transaction.PointsRedeemed,
                    new EntryContext(LedgerEntryType.Redeem, TransactionId: transaction.Id), null, ct);
                if (allocation.Shortfall > 0)
                {
                    throw new InvalidOperationException("Redemption exceeded the spendable points checked in this transaction.");
                }
            }
            if (transaction.PointsEarned > 0)
            {
                // BR-E06: one lot per earning sale; none when it earns 0.
                ledger.CreditNewLot(customerId, transaction.PointsEarned, PointLotSource.Earn, transaction.Id,
                    ExpiryCalculator.ExpiresAt(occurredAt, settings.ExpiryDays, settings.TimeZone),
                    new EntryContext(LedgerEntryType.Earn, TransactionId: transaction.Id),
                    earnedAt: occurredAt);
            }
            // What the customer can spend now, as their wallet shows it: lots past expiry (waiting for the expiry
            // job, or earned on a back-dated import) don't count. Saved first so the query sees this sale's lots.
            await uow.SaveChangesAsync(ct);
            balance = await ledger.GetSpendablePointsAsync(customerId, ct);
            AddSaleNotification(transaction, store, balance.Value);
        }
        return new SaleResult(transaction, balance, Replayed: false);
    }

    private async Task<VoidResult> VoidCoreAsync(Guid transactionId, ProgramSettingsSnapshot settings, CancellationToken ct)
    {
        var transaction = await uow.LoyaltySalesRepository.FindSaleAsync(t => t.Id == transactionId && t.OrganizationId == OrgId, ct)
            ?? throw new DomainError(ErrorCodes.NotFound, "Sale not found.");
        if (transaction.Status == TransactionStatus.Voided)
        {
            throw new DomainError(ErrorCodes.TransactionAlreadyVoided, "This sale is already voided.");
        }
        if (await uow.LoyaltySalesRepository.HasOpenRefundExceptionAsync(transactionId, ct))
        {
            throw new DomainError(ErrorCodes.ValidationError, "This sale has a refund exception; decide it instead of voiding.");
        }

        var now = clock.GetUtcNow();
        int restored = 0, reversed = 0, shortfall = 0;
        if (transaction.CustomerId is { } customerId)
        {
            var entry = new EntryContext(LedgerEntryType.Reversal, TransactionId: transactionId,
                Reason: "Sale voided", CreatedBy: ActorId);

            restored = await RestoreRedeemedPointsAsync(transaction, entry, settings, now, ct);

            if (transaction.PointsEarned > 0)
            {
                var earnLotId = await uow.LoyaltySalesRepository.FindEarnLotIdAsync(transactionId, ct);
                var allocation = await ledger.DebitAsync(customerId, transaction.PointsEarned, entry, earnLotId, ct);
                reversed = allocation.Allocated;
                shortfall = allocation.Shortfall;
            }
        }

        transaction.Status = TransactionStatus.Voided;
        transaction.VoidedAt = now;
        transaction.VoidedBy = ActorId;
        Audit("loyalty.transaction.void", transactionId, transaction.StoreId, $"restored {restored}, reversed {reversed}, shortfall {shortfall}");
        return new VoidResult(transaction, restored, reversed, shortfall, null);
    }

    private async Task<int> RestoreRedeemedPointsAsync(
        LoyaltyTransaction transaction, EntryContext entry, ProgramSettingsSnapshot settings, DateTimeOffset now, CancellationToken ct)
    {
        var redeemed = await uow.LoyaltySalesRepository.ListRedeemEntriesAsync(transaction.Id, ct);
        if (redeemed.Count == 0)
        {
            return 0;
        }

        var lots = await uow.LoyaltySalesRepository.ListLotsAsync(redeemed.Select(e => e.LotId!.Value).ToList(), ct);
        var toNewLot = 0;
        DateTimeOffset? earliestExpiry = null;
        foreach (var redeem in redeemed)
        {
            var lot = lots[redeem.LotId!.Value];
            var points = -redeem.Points;
            if (lot.Status != PointLotStatus.Expired && !ExpiryCalculator.IsExpired(lot.ExpiresAt, now))
            {
                ledger.CreditExistingLot(lot, points, entry);
            }
            else
            {
                toNewLot += points;
                earliestExpiry = earliestExpiry is { } soonest && soonest < lot.ExpiresAt ? soonest : lot.ExpiresAt;
            }
        }

        if (toNewLot > 0)
        {
            ledger.CreditNewLot(transaction.CustomerId!.Value, toNewLot, PointLotSource.Restore, transaction.Id,
                RefundCalculator.RestoreExpiresAt(earliestExpiry!.Value, now, settings.RefundRestoreMinDays, settings.TimeZone),
                entry);
        }
        return -redeemed.Sum(e => e.Points);
    }

    private async Task<SaleQuote> QuoteCoreAsync(SaleInput input, bool voided, ProgramSettingsSnapshot settings, CancellationToken ct)
    {
        if (input.Lines.Count == 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "A sale needs at least one line.");
        }
        var gross = input.Lines.Sum(l => EarnCalculator.LineTotalCents(l.Qty, l.UnitPriceCents));
        if (input.DiscountCents < 0 || input.DiscountCents > gross)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Discount must be between 0 and the gross amount.");
        }

        int? spendable = null;
        var redemption = RedemptionResult.None;
        if (input.CustomerId is { } customerId)
        {
            var member = await ledger.GetActiveMemberAsync(customerId, ct);
            if (member.OrganizationId != OrgId)
            {
                throw new DomainError(ErrorCodes.CustomerNotFound, "Customer not found.");
            }
            spendable = await ledger.GetSpendablePointsAsync(customerId, ct);
            if (!voided)
            {
                redemption = RedemptionCalculator.Calculate(input.RedeemPoints, spendable.Value, gross - input.DiscountCents, settings);
            }
        }
        else if (input.RedeemPoints > 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Only a member can redeem points.");
        }

        var amounts = EarnCalculator.Calculate(gross, input.DiscountCents, input.TaxCents, redemption.ValueCents, voided, settings);
        if (input.CustomerId is null)
        {
            // BR-I03: a non-member sale earns nothing.
            amounts = amounts with { PointsEarned = 0 };
        }
        return new SaleQuote(amounts, redemption, spendable, RedeemRules.From(settings));
    }

    private async Task<SaleResult> ReplayAsync(LoyaltyTransaction existing, CommitSaleInput input, CancellationToken ct)
    {
        var sale = input.Sale;
        var gross = sale.Lines.Sum(l => EarnCalculator.LineTotalCents(l.Qty, l.UnitPriceCents));
        var sameSale = existing.CustomerId == sale.CustomerId
            && existing.GrossCents == gross
            && existing.DiscountCents == sale.DiscountCents
            && existing.TaxCents == sale.TaxCents;
        if (!sameSale)
        {
            throw new DomainError(ErrorCodes.DuplicateTransaction,
                $"Sale {input.PosRef} was already recorded at this store with different amounts.");
        }

        logger.LogInformation("Sale {PosRef} at store {StoreId} replayed: returning transaction {TransactionId} unchanged",
            input.PosRef, sale.StoreId, existing.Id);
        int? balance = existing.CustomerId is { } customerId
            ? await ledger.GetSpendablePointsAsync(customerId, ct)
            : null;
        return new SaleResult(existing, balance, Replayed: true);
    }

    private void AddSaleNotification(LoyaltyTransaction transaction, Location store, int balance)
    {
        var customerId = transaction.CustomerId!.Value;
        var data = new { transaction_id = transaction.Id, store_id = store.Id };
        var balanceText = $"Your balance is {CustomerText.Points(balance)}.";
        if (transaction.PointsEarned > 0)
        {
            var used = transaction.PointsRedeemed > 0
                ? $"You used {CustomerText.Points(transaction.PointsRedeemed)} ({CustomerText.Money(transaction.PointsValueCents)}) and earned "
                : "You earned ";
            notifications.Add(customerId, NotificationType.PointsEarned,
                $"You earned {CustomerText.Points(transaction.PointsEarned)}",
                $"{used}{CustomerText.Points(transaction.PointsEarned)} at {store.Name}. {balanceText}", data);
        }
        else if (transaction.PointsRedeemed > 0)
        {
            notifications.Add(customerId, NotificationType.PointsRedeemed,
                $"You used {CustomerText.Points(transaction.PointsRedeemed)}",
                $"You saved {CustomerText.Money(transaction.PointsValueCents)} at {store.Name}. {balanceText}", data);
        }
    }
}
