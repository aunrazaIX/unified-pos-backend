using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Staff views of the organization's loyalty members, and point corrections with a required reason (BR-A01).</summary>
public sealed class LoyaltyCustomerAdminService(
    IUnitOfWork uow,
    IRequestContext request,
    LoyaltyLedgerService ledger,
    LoyaltySettingsService settingsService,
    ILoyaltyCustomerService customers,
    TimeProvider clock,
    ILogger<LoyaltyCustomerAdminService> logger) : LoyaltyServiceBase(uow, request), ILoyaltyCustomerAdminService
{
    public const int MaxPageSize = 100;
    public const int LedgerEntriesShown = 200;
    public const int MaxReasonLength = 500;
    private const int MinPhoneFragmentDigits = 4;

    /// <summary>Members matching member code, phone, email or name. Callers mask phone and email (rule 9).</summary>
    public async Task<Page<AdminCustomerRow>> SearchAsync(string? q, int page, int pageSize, CancellationToken ct)
    {
        EnsureStaffRead();
        (page, pageSize) = LoyaltyCustomerService.ClampPage(page, pageSize);
        var rows = await uow.LoyaltyAdminRepository.SearchMembersAsync(OrgId, ToSearch(q), (page - 1) * pageSize, pageSize + 1, ct);
        return new Page<AdminCustomerRow>(rows.Take(pageSize).ToList(), page, pageSize, rows.Count > pageSize);
    }

    public async Task<AdminCustomerDetail> GetDetailAsync(Guid customerId, CancellationToken ct)
    {
        EnsureStaffRead();
        var member = await FindMemberAsync(customerId, ct);
        var wallet = await customers.GetWalletAsync(customerId, ct);
        return new AdminCustomerDetail(
            member, wallet, await ledger.GetBalanceAsync(customerId, ct),
            await uow.LoyaltyAdminRepository.ListLotsAsync(customerId, ct),
            await uow.LoyaltyAdminRepository.ListRecentEntriesAsync(customerId, LedgerEntriesShown, ct));
    }

    /// <summary>
    /// Positive points become a new lot with normal expiry; negative points are taken from lots oldest first. A
    /// removal larger than the spendable points is refused, so the balance never goes negative.
    /// </summary>
    public async Task<AdjustmentResult> AdjustAsync(Guid customerId, int points, string reason, CancellationToken ct)
    {
        EnsureAdmin();
        if (points == 0)
        {
            throw new DomainError(ErrorCodes.ValidationError, "Points must not be 0.");
        }
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > MaxReasonLength)
        {
            throw new DomainError(ErrorCodes.ValidationError, $"A reason is required (at most {MaxReasonLength} characters).");
        }

        var settings = await settingsService.GetAsync(OrgId, ct);
        var result = await uow.ExecuteAsync(async () =>
        {
            await FindMemberAsync(customerId, ct);
            var now = clock.GetUtcNow();
            var before = await ledger.GetBalanceAsync(customerId, ct);
            var entry = new EntryContext(LedgerEntryType.Adjust, Reason: reason.Trim(), CreatedBy: ActorId);
            if (points > 0)
            {
                ledger.CreditNewLot(customerId, points, PointLotSource.Adjust, null,
                    ExpiryCalculator.ExpiresAt(now, settings.ExpiryDays, settings.TimeZone), entry);
            }
            else
            {
                var spendable = await ledger.GetSpendablePointsAsync(customerId, ct);
                if (spendable < -points)
                {
                    throw new DomainError(ErrorCodes.InsufficientPoints, $"Can't remove {-points} points: {spendable} available.");
                }
                await ledger.DebitAsync(customerId, -points, entry, null, ct);
            }
            Audit("loyalty.customer.adjust", customerId, reason: $"{points} points ({before} -> {before + points}): {entry.Reason}");
            return new AdjustmentResult(points, before, before + points);
        }, ct);

        // The reason is free text and may hold personal data: it is in the audit trail, not the app log.
        logger.LogInformation("Adjustment of {Points} points for customer {CustomerId} by user {UserId}: balance {Before} -> {After}",
            points, customerId, ActorId, result.BalanceBefore, result.BalanceAfter);
        return result;
    }

    private async Task<LoyaltyMember> FindMemberAsync(Guid customerId, CancellationToken ct) =>
        await uow.LoyaltyMemberRepository.FindMemberAsync(m => m.CustomerId == customerId && m.OrganizationId == OrgId, ct, tracked: false)
            ?? throw new DomainError(ErrorCodes.CustomerNotFound, "Customer not found.");

    private static MemberSearch ToSearch(string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return new MemberSearch(null, null, null, null);
        }
        var text = q.Trim();
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        var isNumberFragment = digits.Length >= MinPhoneFragmentDigits && text.All(ch => char.IsAsciiDigit(ch) || ch is '-' or ' ' or '(' or ')' or '+');
        return new MemberSearch(text, MemberCode.Normalize(text), Phones.ToE164(text), isNumberFragment ? digits : null);
    }
}
