using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Application.Services;

// Evaluates the executable discount subset against a priced cart. Pure and deterministic: no I/O, no clock reads.
public static class DiscountEngine
{
    public const string ActiveState = "active";
    public const string PosChannel = "pos";
    private const int BasisPointsScale = 10_000;

    public sealed record CartLine(Guid ProductId, Guid CategoryId, int Quantity, long UnitPriceCents)
    {
        public long TotalCents => checked(UnitPriceCents * Quantity);
    }

    /// <summary>Features execution does not support; an empty list means the configuration may be activated.</summary>
    public static List<string> UnsupportedFeatures(ConfigurationInput value)
    {
        var blockers = new List<string>();
        switch (value.Benefit)
        {
            case Percentage or FixedItem or FixedCart or SpecialPrice or Threshold: break;
            case NextVoucher: blockers.Add("voucher-integration-required"); break;
            case Shipping: blockers.Add("shipping-integration-required"); break;
            case Cashback: blockers.Add("award-ledger-and-settlement-required"); break;
            case Loyalty: blockers.Add("loyalty-ledger-required"); break;
            case Subscription: blockers.Add("subscription-billing-required"); break;
            default: blockers.Add("benefit-type-not-executable"); break;
        }
        if (value.Reward != null) blockers.Add("reward-target-not-executable");
        if (value.Availability.Channel == "ecommerce") blockers.Add("ecommerce-channel-not-executable");
        if (value.Audience.Kind != "everyone") blockers.Add("customer-eligibility-integration-required");
        if (value.Usage.TotalUses.HasValue || value.Usage.UsesPerCustomer.HasValue) blockers.Add("redemption-ledger-required");
        if (value.Application.Method == "approval") blockers.Add("discount-approval-not-implemented");
        if (value.Combination.Mode == "combinable") blockers.Add("combination-evaluation-not-implemented");
        return blockers;
    }

    public static bool IsAvailable(ConfigurationInput value, Guid storeId, DateTimeOffset now)
    {
        var availability = value.Availability;
        if (availability.StoreIds.Length > 0 && !availability.StoreIds.Contains(storeId)) return false;
        if (availability.Channel is not ("both" or PosChannel)) return false;
        if (availability.StartsAt > now || availability.EndsAt <= now) return false;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(availability.TimeZone, out var zone)) return false;
        var local = TimeZoneInfo.ConvertTime(now, zone);
        if (availability.Weekdays.Length > 0 && !availability.Weekdays.Contains((int)local.DayOfWeek)) return false;
        var time = TimeOnly.FromDateTime(local.DateTime);
        return availability.DailyStart is not TimeOnly start || (time >= start && time < availability.DailyEnd);
    }

    /// <summary>Returns the saving in minor units, or 0 when the cart does not qualify.</summary>
    public static long Saving(ConfigurationInput value, IReadOnlyList<CartLine> cart, IReadOnlySet<Guid> globalExclusions)
    {
        var eligible = cart.Where(x => !globalExclusions.Contains(x.ProductId) && Matches(value.Qualifying, x)).ToArray();
        if (eligible.Length == 0) return 0;
        var basis = value.Conditions.ExcludedItemsCountForMinimum ? cart : eligible;
        if (value.Conditions.MinimumSpendMinor > basis.Sum(x => x.TotalCents)) return 0;
        if (value.Conditions.MinimumQuantity > basis.Sum(x => x.Quantity)) return 0;
        var eligibleTotal = eligible.Sum(x => x.TotalCents);
        var units = value.Usage.ApplicationsPerSale;
        var saving = value.Benefit switch
        {
            Percentage { Level: "cart" } p => Share(eligibleTotal, p.BasisPoints),
            Percentage p => PerUnit(eligible, units, (price, count) => Share(checked(price * count), p.BasisPoints)),
            FixedItem f => PerUnit(eligible, units, (price, count) => checked(Math.Min(f.AmountMinor, price) * count)),
            SpecialPrice s => PerUnit(eligible, units, (price, count) => checked(Math.Max(0, price - s.PriceMinor) * count)),
            FixedCart f => Math.Min(f.AmountMinor, eligibleTotal),
            Threshold t when eligibleTotal >= t.ThresholdMinor => Share(eligibleTotal, t.BasisPoints),
            _ => 0
        };
        if (value.Conditions.MaximumSavingMinor is long maximum) saving = Math.Min(saving, maximum);
        return Math.Clamp(saving, 0, eligibleTotal);
    }

    public static long Share(long amount, int basisPoints) => checked(amount * basisPoints) / BasisPointsScale;

    public static int BasisPointsOf(long saving, long gross) => gross <= 0 ? 0 : (int)Math.Ceiling(checked(saving * (decimal)BasisPointsScale) / gross);

    private static bool Matches(Target target, CartLine line)
    {
        if (target.ExcludedProductIds.Contains(line.ProductId) || target.ExcludedCategoryIds.Contains(line.CategoryId)) return false;
        return target.Mode switch
        {
            "products" => target.ProductIds.Contains(line.ProductId),
            "categories" => target.CategoryIds.Contains(line.CategoryId),
            _ => true
        };
    }

    // Unit benefits favour the customer: the highest-priced units are discounted first when applications are capped.
    // Percentages round once per line rather than per unit, so a split quantity never loses minor units.
    private static long PerUnit(IEnumerable<CartLine> lines, int? cap, Func<long, int, long> lineSaving)
    {
        var remaining = cap ?? int.MaxValue;
        var saving = 0L;
        foreach (var line in lines.OrderByDescending(x => x.UnitPriceCents).ThenBy(x => x.ProductId))
        {
            var units = Math.Min(line.Quantity, remaining);
            saving = checked(saving + lineSaving(line.UnitPriceCents, units));
            remaining -= units;
            if (remaining == 0) break;
        }
        return saving;
    }
}
