using System.Text.Json;
using System.Text.RegularExpressions;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Application.Validation;

public sealed class DiscountValidation
{
    private readonly Dictionary<string, string[]> errors = [];
    private void Check(bool valid, string field, string message) { if (!valid) errors.TryAdd(field, [message]); }
    private void Choice(string? value, string field, params string[] choices) => Check(value != null && choices.Contains(value), field, $"Choose one of: {string.Join(", ", choices)}.");
    private void Money(long value, string field) => Check(value is > 0 and <= MaximumMinor, field, $"Use integer minor units from 1 to {MaximumMinor}.");
    private void Quantity(int value, string field) => Check(value is > 0 and <= MaximumQuantity, field, $"Use an integer from 1 to {MaximumQuantity}.");
    private void Percent(int value, string field) => Check(value is > 0 and <= 10000, field, "Use 1–10000 basis points (0.01–100%).");
    private void Text(string? value, string field, int max, bool required = false) => Check(value != null && value.Length <= max && (!required || !string.IsNullOrWhiteSpace(value)), field, $"{(required ? "Required; " : "")}maximum {max} characters.");
    private Guid[] Ids(Guid[]? value, string field, int max = 100)
    {
        Check(value != null && value.Length <= max && !value.Contains(Guid.Empty), field, $"Use at most {max} non-empty UUIDs.");
        return value?.Distinct().Order().ToArray() ?? [];
    }
    private void ThrowIfInvalid() { if (errors.Count > 0) throw new FieldValidationException(errors); }

    public static ConfigurationInput Normalize(ConfigurationInput input, string currency)
    {
        if (input == null) throw Error("configuration", "Configuration is required.");
        var value = JsonSerializer.Deserialize<ConfigurationInput>(JsonSerializer.Serialize(input, JsonOptions), JsonOptions)!;
        var validation = new DiscountValidation();
        validation.Configuration(value, currency);
        validation.ThrowIfInvalid();
        return value;
    }
    public static FieldValidationException Error(string field, string message) => new(new() { [field] = [message] });
    public static Guid[] PolicyIds(Guid[]? ids)
    {
        var validation = new DiscountValidation();
        var result = validation.Ids(ids, "productIds", 500);
        validation.ThrowIfInvalid();
        return result;
    }
    public static string TypeOf(Benefit benefit) => benefit switch
    {
        Percentage => "percentage", FixedItem => "fixed-item", FixedCart => "fixed-cart", SpecialPrice => "special-price",
        QuantityTiers => "quantity-tier", SpendTiers => "spend-tier", Graduated => "graduated", Threshold => "threshold",
        Bundle => "bundle", MixMatch => "mix-match", CrossCategory => "cross-category", BuyGet => "buy-get",
        SecondItem => "second-item", Cheapest => "cheapest", FreeGift => "free-gift", NextVoucher => "next-voucher",
        Shipping => "shipping", Cashback => "cashback", Loyalty => "loyalty", Subscription => "subscription",
        _ => throw Error("benefit.type", "Choose a supported discount type.")
    };
    public static bool HasRewardSelection(Benefit benefit) => benefit is BuyGet or FreeGift or NextVoucher;

    private void Configuration(ConfigurationInput value, string currency)
    {
        Text(value.Name, "name", 100, true); Text(value.Description, "description", 1000);
        Check(value.Currency == null || value.Currency == currency, "currency", "Currency must match the target organization; conversion is not supported.");
        value.Name = value.Name?.Trim() ?? ""; value.Description = value.Description?.Trim() ?? ""; value.Currency = currency;
        ValidateBenefit(value.Benefit);
        value.Qualifying ??= new(); ValidateTarget(value.Qualifying, "qualifying");
        if (HasRewardSelection(value.Benefit)) { value.Reward ??= new(); ValidateTarget(value.Reward, "reward"); }
        else { Check(value.Reward == null, "reward", "This discount type has no separate reward selection; omit reward."); value.Reward = null; }
        if (value.Benefit is Bundle { Composition: "one-each" } bundle)
            Check(value.Qualifying.Mode == "products" && value.Qualifying.ProductIds.Length == bundle.Quantity,
                "benefit.quantity", "One-each bundles require an explicit product selection with exactly one unit per selected product.");
        value.Application ??= new();
        Choice(value.Application.Method, "application.method", "manual", "automatic", "coupon", "approval");
        if (value.Application.Method == "coupon")
        {
            var coupon = value.Application.Coupon?.Trim().ToUpperInvariant() ?? "";
            Check(Regex.IsMatch(coupon, "^[A-Z0-9][A-Z0-9_-]{0,63}$", RegexOptions.CultureInvariant), "application.coupon", "Use 1–64 ASCII letters, digits, hyphens or underscores, starting with a letter/digit.");
            value.Application.Coupon = coupon;
        }
        else value.Application.Coupon = null;
        value.Availability ??= new(); ValidateAvailability(value.Availability);
        value.Conditions ??= new();
        if (value.Conditions.MinimumSpendMinor is long spend) Money(spend, "conditions.minimumSpendMinor");
        if (value.Conditions.MinimumQuantity is int quantity) Quantity(quantity, "conditions.minimumQuantity");
        if (value.Conditions.MaximumSavingMinor is long cap) Money(cap, "conditions.maximumSavingMinor");
        value.Usage ??= new();
        if (value.Usage.TotalUses is int total) Quantity(total, "usage.totalUses");
        if (value.Usage.UsesPerCustomer is int customer) Quantity(customer, "usage.usesPerCustomer");
        if (value.Usage.ApplicationsPerSale is int sale) Quantity(sale, "usage.applicationsPerSale");
        Check(!value.Usage.TotalUses.HasValue || !value.Usage.UsesPerCustomer.HasValue || value.Usage.UsesPerCustomer <= value.Usage.TotalUses,
            "usage.usesPerCustomer", "Per-customer uses cannot exceed total uses.");
        value.Audience ??= new();
        Choice(value.Audience.Kind, "audience.kind", "everyone", "first-purchase", "group", "birthday", "employee", "student", "subscriber", "reengagement");
        if (value.Audience.Notes != null) Text(value.Audience.Notes, "audience.notes", 1000);
        if (value.Audience.Kind == "everyone") value.Audience.Reference = null;
        else if (value.Audience.Kind == "group") Check(value.Audience.Reference != null, "audience.reference", "A structured group/membership reference is required.");
        if (value.Audience.Reference is { } reference)
        {
            Text(reference.Provider, "audience.reference.provider", 64, true);
            Text(reference.SubjectType, "audience.reference.subjectType", 100, true);
            Text(reference.ExternalId, "audience.reference.externalId", 100, true);
        }
        value.Combination ??= new();
        Choice(value.Combination.Mode, "combination.mode", "exclusive", "best", "combinable");
        Choice(value.Combination.CalculationOrder, "combination.calculationOrder", "product-first", "cart-first");
        Check(value.Combination.Priority is >= 0 and <= MaximumQuantity, "combination.priority", "Use a priority from 0 to 1000000; lower is first.");
        if (value.Combination.Mode == "combinable")
        {
            Check(value.Combination.Groups is { Length: > 0 and <= 5 }, "combination.groups", "Choose 1–5 permitted groups.");
            foreach (var group in value.Combination.Groups ?? []) Choice(group, "combination.groups", "product", "cart", "shipping", "loyalty", "voucher");
            value.Combination.Groups = value.Combination.Groups?.Distinct().Order().ToArray() ?? [];
        }
        else value.Combination.Groups = [];
    }
    private void ValidateTarget(Target value, string path)
    {
        Choice(value.Mode, path + ".mode", "all", "categories", "products");
        value.CategoryIds = Ids(value.CategoryIds, path + ".categoryIds");
        value.ProductIds = Ids(value.ProductIds, path + ".productIds");
        value.ExcludedCategoryIds = Ids(value.ExcludedCategoryIds, path + ".excludedCategoryIds");
        value.ExcludedProductIds = Ids(value.ExcludedProductIds, path + ".excludedProductIds");
        Check(value.Mode != "categories" || value.CategoryIds.Length > 0, path + ".categoryIds", "Choose at least one category.");
        Check(value.Mode != "products" || value.ProductIds.Length > 0, path + ".productIds", "Choose at least one product.");
        Check(value.Mode == "categories" || value.CategoryIds.Length == 0, path + ".categoryIds", "Category inclusions require categories mode.");
        if (value.Mode != "categories") value.CategoryIds = [];
        Check(value.Mode == "products" || value.ProductIds.Length == 0, path + ".productIds", "Product inclusions require products mode.");
        if (value.Mode != "products") value.ProductIds = [];
        Check(value.Mode != "categories" || value.CategoryIds.Except(value.ExcludedCategoryIds).Any(), path, "Every selected category is excluded.");
        Check(value.Mode != "products" || value.ProductIds.Except(value.ExcludedProductIds).Any(), path, "Every selected product is excluded.");
    }
    private void ValidateAvailability(Availability value)
    {
        value.StoreIds = Ids(value.StoreIds, "availability.storeIds");
        Choice(value.Channel, "availability.channel", "both", "pos", "ecommerce");
        Check(!value.StartsAt.HasValue || !value.EndsAt.HasValue || value.EndsAt > value.StartsAt, "availability.endsAt", "End must be after start.");
        value.TimeZone = string.IsNullOrWhiteSpace(value.TimeZone) ? "UTC" : value.TimeZone.Trim();
        Check(value.TimeZone.Length <= 100 && TimeZoneInfo.TryFindSystemTimeZoneById(value.TimeZone, out var zone) && (value.TimeZone == "UTC" || zone.HasIanaId),
            "availability.timeZone", "Use a valid IANA time zone, such as Asia/Karachi, or UTC.");
        Check(value.Weekdays != null && value.Weekdays.Length <= 7 && value.Weekdays.All(day => day is >= 0 and <= 6), "availability.weekdays", "Use weekdays 0 (Sunday) to 6 (Saturday). Empty means every day.");
        value.Weekdays = value.Weekdays?.Distinct().Order().ToArray() ?? [];
        Check(value.DailyStart.HasValue == value.DailyEnd.HasValue && (!value.DailyStart.HasValue || value.DailyEnd > value.DailyStart),
            "availability.dailyEnd", "Provide both daily times with end after start. Overnight windows are unsupported; split them into separate offers.");
        Check((value.DailyStart?.Ticks ?? 0) % TimeSpan.TicksPerMinute == 0 && (value.DailyEnd?.Ticks ?? 0) % TimeSpan.TicksPerMinute == 0,
            "availability.dailyStart", "Daily times must have minute precision.");
    }
    private void ValidateValue(Value? value, string path, params string[] methods)
    {
        if (value == null) { Check(false, path, "A benefit value is required."); return; }
        Choice(value.Method, path + ".method", methods);
        switch (value.Method)
        {
            case "free": value.BasisPoints = 0; value.AmountMinor = 0; break;
            case "percentage":
                Percent(value.BasisPoints ?? 0, path + ".basisPoints");
                Check(value.AmountMinor == null, path + ".amountMinor", "Percentage benefits cannot include a monetary value."); break;
            case "amount": case "price":
                Money(value.AmountMinor ?? 0, path + ".amountMinor");
                Check(value.BasisPoints == null, path + ".basisPoints", "Monetary benefits cannot include a percentage."); break;
        }
    }
    private void QuantityBands(QuantityTier[]? tiers, bool graduated)
    {
        Check(tiers is { Length: > 0 and <= 10 }, "benefit.tiers", "Provide 1–10 ascending, distinct tiers.");
        var previous = 0;
        foreach (var (tier, index) in (tiers ?? []).Select((tier, index) => (tier, index)))
        {
            var path = $"benefit.tiers[{index}]";
            if (tier == null) { Check(false, path, "Tier is required."); continue; }
            Quantity(tier.MinimumQuantity, path + ".minimumQuantity");
            Check(tier.MinimumQuantity > previous, path + ".minimumQuantity", "Thresholds must be strictly increasing."); previous = tier.MinimumQuantity;
            ValidateValue(tier.Value, path + ".value", graduated ? ["percentage", "price"] : ["percentage", "amount", "price"]);
        }
        Check((tiers ?? []).Where(x => x?.Value != null).Select(x => x.Value.Method).Distinct().Count() <= 1, "benefit.tiers", "Use the same benefit method for all tiers.");
    }
    private void ValidateBenefit(Benefit? benefit)
    {
        switch (benefit)
        {
            case Percentage value: Percent(value.BasisPoints, "benefit.basisPoints"); Choice(value.Level, "benefit.level", "item", "cart"); break;
            case FixedItem value: Money(value.AmountMinor, "benefit.amountMinor"); break;
            case FixedCart value: Money(value.AmountMinor, "benefit.amountMinor"); break;
            case SpecialPrice value: Money(value.PriceMinor, "benefit.priceMinor"); break;
            case QuantityTiers value: QuantityBands(value.Tiers, false); break;
            case Graduated value: QuantityBands(value.Tiers, true); break;
            case SpendTiers value:
                Check(value.Tiers is { Length: > 0 and <= 10 }, "benefit.tiers", "Provide 1–10 ascending, distinct tiers.");
                long previous = 0;
                foreach (var (tier, index) in (value.Tiers ?? []).Select((tier, index) => (tier, index)))
                {
                    var path = $"benefit.tiers[{index}]";
                    if (tier == null) { Check(false, path, "Tier is required."); continue; }
                    Money(tier.MinimumSpendMinor, path + ".minimumSpendMinor");
                    Check(tier.MinimumSpendMinor > previous, path + ".minimumSpendMinor", "Thresholds must be strictly increasing."); previous = tier.MinimumSpendMinor;
                    ValidateValue(tier.Value, path + ".value", "percentage", "amount");
                }
                Check((value.Tiers ?? []).Where(x => x?.Value != null).Select(x => x.Value.Method).Distinct().Count() <= 1, "benefit.tiers", "Use the same benefit method for all tiers."); break;
            case Threshold value: Money(value.ThresholdMinor, "benefit.thresholdMinor"); Percent(value.BasisPoints, "benefit.basisPoints"); break;
            case Bundle value: Quantity(value.Quantity, "benefit.quantity"); Money(value.PriceMinor, "benefit.priceMinor"); Choice(value.Composition, "benefit.composition", "any", "one-each"); break;
            case MixMatch value: Quantity(value.Quantity, "benefit.quantity"); Money(value.PriceMinor, "benefit.priceMinor"); break;
            case BuyGet value:
                Quantity(value.BuyQuantity, "benefit.buyQuantity"); Quantity(value.RewardQuantity, "benefit.rewardQuantity");
                ValidateValue(value.Reward, "benefit.reward", "free", "percentage", "amount", "price");
                Choice(value.Selection, "benefit.selection", "cheapest", "most-expensive", "customer"); break;
            case SecondItem value: Percent(value.BasisPoints, "benefit.basisPoints"); Choice(value.Selection, "benefit.selection", "cheaper", "second-scanned"); break;
            case Cheapest value:
                Quantity(value.BuyQuantity, "benefit.buyQuantity"); Quantity(value.RewardQuantity, "benefit.rewardQuantity"); Percent(value.BasisPoints, "benefit.basisPoints");
                Check(value.RewardQuantity <= value.BuyQuantity, "benefit.rewardQuantity", "Reward quantity cannot exceed the qualifying quantity."); break;
            case FreeGift value: Quantity(value.RewardQuantity, "benefit.rewardQuantity"); Choice(value.Selection, "benefit.selection", "customer", "cheapest"); break;
            case NextVoucher value: ValidateValue(value.Value, "benefit.value", "percentage", "amount"); Check(value.ValidDays is > 0 and <= 3650, "benefit.validDays", "Use 1–3650 days."); break;
            case Shipping value: ValidateValue(value.Value, "benefit.value", "free", "percentage", "amount"); break;
            case Cashback value:
                ValidateValue(value.Value, "benefit.value", "percentage", "amount"); Choice(value.Destination, "benefit.destination", "store-credit", "external");
                Check(value.DelayDays is >= 0 and <= 3650, "benefit.delayDays", "Use 0–3650 days; zero means no configured delay."); break;
            case Loyalty value: Quantity(value.Points, "benefit.points"); Money(value.AmountMinor, "benefit.amountMinor"); break;
            case Subscription value: Percent(value.BasisPoints, "benefit.basisPoints"); Check(value.Cycles is > 0 and <= 1200, "benefit.cycles", "Use 1–1200 cycles."); break;
            default: Check(false, "benefit", "A supported typed benefit is required."); break;
        }
    }
}
