using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Rules;
using UnifiedPOS.Domain.Loyalty.Settings;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Application.LoyaltyProgram;

public sealed record SaleLineInput(string Sku, string Description, string Category, decimal Qty, long UnitPriceCents);

/// <param name="CustomerId">The identified member, or null for a non-member sale (BR-I03).</param>
/// <param name="RedeemPoints">Points the customer asked to use; 0 for none.</param>
public sealed record SaleInput(
    Guid StoreId,
    Guid? CustomerId,
    IReadOnlyList<SaleLineInput> Lines,
    long DiscountCents,
    long TaxCents,
    int RedeemPoints);

/// <summary>The redemption settings in force (BR-X01, BR-X03), so the register can offer valid amounts.</summary>
public sealed record RedeemRules(int MinPoints, int IncrementPoints, int PointsPerDollar)
{
    public static RedeemRules From(ProgramSettingsSnapshot settings) =>
        new(settings.RedeemMinPoints, settings.RedeemIncrementPoints, settings.RedeemPointsPerDollar);
}

/// <param name="SpendablePoints">The member's points available before this sale; null for a non-member.</param>
public sealed record SaleQuote(SaleAmounts Amounts, RedemptionResult Redemption, int? SpendablePoints, RedeemRules Redeem);

/// <param name="OccurredAt">The POS time of the sale; now if omitted. Earned points expire from this date.</param>
/// <param name="Voided">A sale that arrives already voided (batch import): recorded, earns and redeems nothing.</param>
public sealed record CommitSaleInput(
    SaleInput Sale,
    string PosRef,
    TransactionSource Source,
    DateTimeOffset? OccurredAt = null,
    bool Voided = false);

/// <param name="Balance">The member's spendable points after the sale (as in their wallet); null for a non-member.</param>
/// <param name="Replayed">True when this <c>(store, pos_ref)</c> was already recorded and nothing changed.</param>
public sealed record SaleResult(LoyaltyTransaction Transaction, int? Balance, bool Replayed);

/// <param name="CustomerName">The member's display name (BR-I02); null for a non-member sale.</param>
public sealed record SaleSummary(LoyaltyTransaction Transaction, string? CustomerName);

/// <param name="Balance">The member's spendable points after the void; null for a non-member sale.</param>
public sealed record VoidResult(LoyaltyTransaction Transaction, int PointsRestored, int PointsReversed, int ShortfallPoints, int? Balance);

/// <param name="DisplayName">First name, or "Member" (BR-I02).</param>
/// <param name="Balance">Points the member can spend now.</param>
public sealed record MemberLookup(LoyaltyMember Member, string DisplayName, int Balance);
