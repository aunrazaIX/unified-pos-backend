using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Domain.Loyalty.Entities;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.API.Loyalty.Contracts;

/// <param name="Qty">Units, or gallons for fuel (up to 3 decimals).</param>
public sealed record SaleLineRequest(string Sku, string Description, string Category, decimal Qty, long UnitPriceCents);

/// <summary>The fields a quote and a sale have in common.</summary>
public interface ISaleRequest
{
    Guid StoreId { get; }
    Guid? CustomerId { get; }
    IReadOnlyList<SaleLineRequest> Lines { get; }
    long DiscountCents { get; }
    long TaxCents { get; }
    int RedeemPoints { get; }
}

internal static class SaleChecks
{
    public const int MaxLines = 200;
    public const int MaxSkuLength = 32;
    public const int MaxDescriptionLength = 200;
    public const int MaxCategoryLength = 32;
    public const long MaxUnitPriceCents = 100_000_000;
    public const decimal MaxQty = 1_000_000m;
    public const int MaxQtyDecimals = 3;

    public static Dictionary<string, string[]> Validate(ISaleRequest sale)
    {
        var errors = new Dictionary<string, string[]>();
        if (sale.StoreId == Guid.Empty)
        {
            errors["store_id"] = ["store_id is required."];
        }
        if (sale.Lines is null or { Count: 0 })
        {
            errors["lines"] = ["A sale needs at least one line."];
        }
        else if (sale.Lines.Count > MaxLines)
        {
            errors["lines"] = [$"At most {MaxLines} lines."];
        }
        else
        {
            for (var i = 0; i < sale.Lines.Count; i++)
            {
                Line(errors, $"lines[{i}]", sale.Lines[i]);
            }
        }
        if (sale.DiscountCents < 0)
        {
            errors["discount_cents"] = ["Must not be negative."];
        }
        if (sale.TaxCents < 0)
        {
            errors["tax_cents"] = ["Must not be negative."];
        }
        if (sale.RedeemPoints < 0)
        {
            errors["redeem_points"] = ["Must not be negative."];
        }
        return errors;
    }

    private static void Line(Dictionary<string, string[]> errors, string path, SaleLineRequest? line)
    {
        if (line is null)
        {
            errors[path] = ["A line is required."];
            return;
        }
        Text(errors, $"{path}.sku", line.Sku, MaxSkuLength);
        Text(errors, $"{path}.description", line.Description, MaxDescriptionLength);
        Text(errors, $"{path}.category", line.Category, MaxCategoryLength);
        if (line.Qty <= 0 || line.Qty >= MaxQty || decimal.Round(line.Qty, MaxQtyDecimals) != line.Qty)
        {
            errors[$"{path}.qty"] = [$"Must be above 0 and below {MaxQty:N0}, with at most {MaxQtyDecimals} decimals."];
        }
        if (line.UnitPriceCents is < 0 or > MaxUnitPriceCents)
        {
            errors[$"{path}.unit_price_cents"] = [$"Must be between 0 and {MaxUnitPriceCents:N0}."];
        }
    }

    private static void Text(Dictionary<string, string[]> errors, string field, string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            errors[field] = [$"Required, at most {maxLength} characters."];
        }
    }

    public static SaleInput ToInput(ISaleRequest r) => new(
        r.StoreId, r.CustomerId,
        r.Lines.Select(l => new SaleLineInput(l.Sku.Trim(), l.Description.Trim(), l.Category.Trim().ToLowerInvariant(), l.Qty, l.UnitPriceCents)).ToList(),
        r.DiscountCents, r.TaxCents, r.RedeemPoints);
}

/// <param name="CustomerId">The identified member; null for a non-member sale (no points, BR-I03).</param>
/// <param name="RedeemPoints">Points the customer asks to use; capped to the amount payable (BR-X04).</param>
public sealed record QuoteRequest(
    Guid StoreId,
    Guid? CustomerId,
    IReadOnlyList<SaleLineRequest> Lines,
    long DiscountCents = 0,
    long TaxCents = 0,
    int RedeemPoints = 0) : ISaleRequest, ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate() => SaleChecks.Validate(this);
}

/// <param name="PosRef">The POS receipt reference: replaying the same sale returns the original (idempotent).</param>
public sealed record CommitSaleRequest(
    Guid StoreId,
    Guid? CustomerId,
    IReadOnlyList<SaleLineRequest> Lines,
    string PosRef,
    long DiscountCents = 0,
    long TaxCents = 0,
    int RedeemPoints = 0) : ISaleRequest, ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = SaleChecks.Validate(this);
        if (string.IsNullOrWhiteSpace(PosRef) || PosRef.Trim().Length > LoyaltyRegisterService.MaxPosRefLength)
        {
            errors["pos_ref"] = [$"Required, at most {LoyaltyRegisterService.MaxPosRefLength} characters."];
        }
        return errors;
    }
}

/// <param name="MinPoints">Fewest points a redemption may use (<c>redeem.min_points</c>).</param>
/// <param name="IncrementPoints">Redemptions are whole multiples of this (<c>redeem.increment_points</c>).</param>
/// <param name="PointsPerDollar">Points worth $1 (<c>redeem.points_per_dollar</c>).</param>
public sealed record RedeemRulesResponse(int MinPoints, int IncrementPoints, int PointsPerDollar);

/// <param name="PointsRedeemed">Points actually used after capping.</param>
/// <param name="RedemptionCapped">True when fewer points than requested were used.</param>
/// <param name="SpendablePoints">The member's points available before the sale; null for a non-member.</param>
/// <param name="Redeem">The redemption settings in force, for the register's quick amounts.</param>
public sealed record QuoteResponse(
    long GrossCents,
    long DiscountCents,
    long TaxCents,
    long PayableBeforePointsCents,
    int RequestedPoints,
    int PointsRedeemed,
    bool RedemptionCapped,
    long PointsValueCents,
    long NetPaidCents,
    long EligibleCents,
    int PointsToEarn,
    int? SpendablePoints,
    RedeemRulesResponse Redeem);

public sealed record SaleLineResponse(
    string Sku, string Description, string Category, decimal Qty, long UnitPriceCents, long LineTotalCents);

/// <param name="CustomerName">The member's first name (or "Member"); filled in sale lists only.</param>
public sealed record TransactionResponse(
    Guid Id,
    Guid StoreId,
    string PosRef,
    Guid? CustomerId,
    string? CustomerName,
    TransactionSource Source,
    long GrossCents,
    long DiscountCents,
    long TaxCents,
    long PayableBeforePointsCents,
    int PointsRedeemed,
    long PointsValueCents,
    long NetPaidCents,
    long EligibleCents,
    int PointsEarned,
    TransactionStatus Status,
    DateTimeOffset OccurredAt,
    DateTimeOffset? VoidedAt,
    IReadOnlyList<SaleLineResponse> Lines);

/// <param name="Balance">The member's spendable points after the sale, for the receipt; null for a non-member.</param>
/// <param name="Replayed">True when this <c>pos_ref</c> was already recorded and nothing changed.</param>
public sealed record SaleResponse(TransactionResponse Transaction, int? Balance, bool Replayed);

/// <param name="Balance">The member's spendable points after the void; null for a non-member sale.</param>
public sealed record VoidResponse(
    TransactionResponse Transaction, int PointsRestored, int PointsReversed, int ShortfallPoints, int? Balance);

/// <param name="DisplayName">First name, or "Member" (BR-I02).</param>
/// <param name="Balance">Points the member can spend now.</param>
public sealed record CustomerLookupResponse(
    Guid CustomerId, string DisplayName, string PhoneLast4, int Balance, CustomerStatus Status, string MemberCode);

internal static class RegisterMappings
{
    public static QuoteResponse ToResponse(this SaleQuote q) => new(
        q.Amounts.GrossCents, q.Amounts.DiscountCents, q.Amounts.TaxCents, q.Amounts.PayableBeforePointsCents,
        q.Redemption.RequestedPoints, q.Redemption.PointsApplied, q.Redemption.Capped, q.Amounts.PointsValueCents,
        q.Amounts.NetPaidCents, q.Amounts.EligibleCents, q.Amounts.PointsEarned, q.SpendablePoints,
        new RedeemRulesResponse(q.Redeem.MinPoints, q.Redeem.IncrementPoints, q.Redeem.PointsPerDollar));

    public static TransactionResponse ToResponse(this LoyaltyTransaction t, string? customerName = null) => new(
        t.Id, t.StoreId, t.PosRef, t.CustomerId, customerName, t.Source, t.GrossCents, t.DiscountCents, t.TaxCents,
        t.PayableBeforePointsCents, t.PointsRedeemed, t.PointsValueCents, t.NetPaidCents, t.EligibleCents, t.PointsEarned,
        t.Status, t.OccurredAt, t.VoidedAt,
        t.Lines.Select(l => new SaleLineResponse(l.Sku, l.Description, l.Category, l.Qty, l.UnitPriceCents, l.LineTotalCents)).ToList());

    public static SaleResponse ToResponse(this SaleResult r) => new(r.Transaction.ToResponse(), r.Balance, r.Replayed);

    public static VoidResponse ToResponse(this VoidResult r) =>
        new(r.Transaction.ToResponse(), r.PointsRestored, r.PointsReversed, r.ShortfallPoints, r.Balance);

    public static CustomerLookupResponse ToResponse(this MemberLookup l) =>
        new(l.Member.CustomerId, l.DisplayName, Phones.Last4(l.Member.PhoneE164), l.Balance, l.Member.Status, l.Member.MemberCode);
}
