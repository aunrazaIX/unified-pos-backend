using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnifiedPOS.Application.DTOs;

public static class DiscountDTO
{
    public const long MaximumMinor = 10_000_000_000;
    public const int MaximumQuantity = 1_000_000;
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class ConfigurationInput
    {
        [Required, StringLength(100)] public string Name { get; set; } = "";
        [StringLength(1000)] public string Description { get; set; } = "";
        [StringLength(3)] public string? Currency { get; set; }
        [Required] public Benefit Benefit { get; set; } = null!;
        public Target Qualifying { get; set; } = new();
        public Target? Reward { get; set; }
        public ApplicationRules Application { get; set; } = new();
        public Availability Availability { get; set; } = new();
        public Conditions Conditions { get; set; } = new();
        public UsageLimits Usage { get; set; } = new();
        public Audience Audience { get; set; } = new();
        public Combination Combination { get; set; } = new();
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class UpdateInput
    {
        [Range(1, long.MaxValue)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long ExpectedRevision { get; set; }
        [Required] public ConfigurationInput Configuration { get; set; } = null!;
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class LifecycleInput
    {
        [Range(1, long.MaxValue)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long ExpectedRevision { get; set; }
        [Required] [RegularExpression("^(draft|configured|active|paused|archived)$")] public string State { get; set; } = "";
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class PolicyInput
    {
        [Range(0, long.MaxValue)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long ExpectedRevision { get; set; }
        [Required, MaxLength(500)] public Guid[] ProductIds { get; set; } = null!;
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Target
    {
        [RegularExpression("^(all|categories|products)$")] public string Mode { get; set; } = "all";
        [MaxLength(100)] public Guid[] CategoryIds { get; set; } = [];
        [MaxLength(100)] public Guid[] ProductIds { get; set; } = [];
        [MaxLength(100)] public Guid[] ExcludedCategoryIds { get; set; } = [];
        [MaxLength(100)] public Guid[] ExcludedProductIds { get; set; } = [];
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class ApplicationRules
    {
        [RegularExpression("^(manual|automatic|coupon|approval)$")] public string Method { get; set; } = "manual";
        [StringLength(64)] public string? Coupon { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Availability
    {
        [MaxLength(100)] public Guid[] StoreIds { get; set; } = [];
        [RegularExpression("^(both|pos|ecommerce)$")] public string Channel { get; set; } = "both";
        [JsonConverter(typeof(InstantConverter))] public DateTimeOffset? StartsAt { get; set; }
        [JsonConverter(typeof(InstantConverter))] public DateTimeOffset? EndsAt { get; set; }
        [StringLength(100)] public string TimeZone { get; set; } = "UTC";
        [MaxLength(7)] public int[] Weekdays { get; set; } = [];
        public TimeOnly? DailyStart { get; set; }
        public TimeOnly? DailyEnd { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Conditions
    {
        [Range(1, MaximumMinor), JsonNumberHandling(JsonNumberHandling.Strict)] public long? MinimumSpendMinor { get; set; }
        [Range(1, MaximumQuantity), JsonNumberHandling(JsonNumberHandling.Strict)] public int? MinimumQuantity { get; set; }
        [Range(1, MaximumMinor), JsonNumberHandling(JsonNumberHandling.Strict)] public long? MaximumSavingMinor { get; set; }
        public bool ExcludedItemsCountForMinimum { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class UsageLimits
    {
        [Range(1, MaximumQuantity), JsonNumberHandling(JsonNumberHandling.Strict)] public int? TotalUses { get; set; }
        [Range(1, MaximumQuantity), JsonNumberHandling(JsonNumberHandling.Strict)] public int? UsesPerCustomer { get; set; }
        [Range(1, MaximumQuantity), JsonNumberHandling(JsonNumberHandling.Strict)] public int? ApplicationsPerSale { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Audience
    {
        [RegularExpression("^(everyone|first-purchase|group|birthday|employee|student|subscriber|reengagement)$")] public string Kind { get; set; } = "everyone";
        public EligibilityReference? Reference { get; set; }
        [StringLength(1000)] public string? Notes { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class EligibilityReference
    {
        [Required, StringLength(64)] public string Provider { get; set; } = "";
        [Required, StringLength(100)] public string SubjectType { get; set; } = "";
        [Required, StringLength(100)] public string ExternalId { get; set; } = "";
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Combination
    {
        [RegularExpression("^(exclusive|best|combinable)$")] public string Mode { get; set; } = "exclusive";
        [MaxLength(5)] public string[] Groups { get; set; } = [];
        [RegularExpression("^(product-first|cart-first)$")] public string CalculationOrder { get; set; } = "product-first";
        [Range(0, MaximumQuantity), JsonNumberHandling(JsonNumberHandling.Strict)] public int Priority { get; set; }
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Percentage), "percentage")]
    [JsonDerivedType(typeof(FixedItem), "fixed-item")]
    [JsonDerivedType(typeof(FixedCart), "fixed-cart")]
    [JsonDerivedType(typeof(SpecialPrice), "special-price")]
    [JsonDerivedType(typeof(QuantityTiers), "quantity-tier")]
    [JsonDerivedType(typeof(SpendTiers), "spend-tier")]
    [JsonDerivedType(typeof(Graduated), "graduated")]
    [JsonDerivedType(typeof(Threshold), "threshold")]
    [JsonDerivedType(typeof(Bundle), "bundle")]
    [JsonDerivedType(typeof(MixMatch), "mix-match")]
    [JsonDerivedType(typeof(BuyGet), "buy-get")]
    [JsonDerivedType(typeof(SecondItem), "second-item")]
    [JsonDerivedType(typeof(Cheapest), "cheapest")]
    [JsonDerivedType(typeof(FreeGift), "free-gift")]
    [JsonDerivedType(typeof(CrossCategory), "cross-category")]
    [JsonDerivedType(typeof(NextVoucher), "next-voucher")]
    [JsonDerivedType(typeof(Shipping), "shipping")]
    [JsonDerivedType(typeof(Cashback), "cashback")]
    [JsonDerivedType(typeof(Loyalty), "loyalty")]
    [JsonDerivedType(typeof(Subscription), "subscription")]
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public abstract class Benefit;
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Percentage : Benefit { [Required, Range(1, 10000)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int BasisPoints { get; set; } [RegularExpression("^(item|cart)$")] public string Level { get; set; } = "item"; }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class FixedItem : Benefit { [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long AmountMinor { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class FixedCart : Benefit { [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long AmountMinor { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class SpecialPrice : Benefit { [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long PriceMinor { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class QuantityTiers : Benefit { [Required, MinLength(1), MaxLength(10)] public QuantityTier[] Tiers { get; set; } = []; }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class SpendTiers : Benefit { [Required, MinLength(1), MaxLength(10)] public SpendTier[] Tiers { get; set; } = []; }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Graduated : Benefit { [Required, MinLength(1), MaxLength(10)] public QuantityTier[] Tiers { get; set; } = []; }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Threshold : Benefit { [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long ThresholdMinor { get; set; } [Required, Range(1, 10000)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int BasisPoints { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Bundle : Benefit { [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int Quantity { get; set; } [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long PriceMinor { get; set; } [RegularExpression("^(any|one-each)$")] public string Composition { get; set; } = "any"; }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class MixMatch : Benefit { [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int Quantity { get; set; } [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long PriceMinor { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public class BuyGet : Benefit
    {
        [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int BuyQuantity { get; set; }
        [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int RewardQuantity { get; set; }
        public Value Reward { get; set; } = new();
        [RegularExpression("^(cheapest|most-expensive|customer)$")] public string Selection { get; set; } = "cheapest";
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class CrossCategory : BuyGet;
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class SecondItem : Benefit { [Required, Range(1, 10000)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int BasisPoints { get; set; } [RegularExpression("^(cheaper|second-scanned)$")] public string Selection { get; set; } = "cheaper"; }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Cheapest : Benefit { [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int BuyQuantity { get; set; } [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int RewardQuantity { get; set; } [Required, Range(1, 10000)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int BasisPoints { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class FreeGift : Benefit { [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int RewardQuantity { get; set; } [RegularExpression("^(customer|cheapest)$")] public string Selection { get; set; } = "customer"; }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class NextVoucher : Benefit { public Value Value { get; set; } = new(); [Required, Range(1, 3650)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int ValidDays { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Shipping : Benefit { public Value Value { get; set; } = new(); }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Cashback : Benefit { public Value Value { get; set; } = new(); [RegularExpression("^(store-credit|external)$")] public string Destination { get; set; } = "store-credit"; [Range(0, 3650)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int DelayDays { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Loyalty : Benefit { [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int Points { get; set; } [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long AmountMinor { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Subscription : Benefit { [Required, Range(1, 10000)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int BasisPoints { get; set; } [Required, Range(1, 1200)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int Cycles { get; set; } }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class Value
    {
        [RegularExpression("^(free|percentage|amount|price)$")] public string Method { get; set; } = "free";
        [Range(0, 10000)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int? BasisPoints { get; set; }
        [Range(0, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long? AmountMinor { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class QuantityTier { [Required, Range(1, MaximumQuantity)] [JsonNumberHandling(JsonNumberHandling.Strict)] public int MinimumQuantity { get; set; } public Value Value { get; set; } = new(); }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public sealed class SpendTier { [Required, Range(1, MaximumMinor)] [JsonNumberHandling(JsonNumberHandling.Strict)] public long MinimumSpendMinor { get; set; } public Value Value { get; set; } = new(); }

    public sealed class InstantConverter : JsonConverter<DateTimeOffset?>
    {
        public override bool HandleNull => true;
        public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return null;
            var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            if (text != null && System.Text.RegularExpressions.Regex.IsMatch(text, @"(Z|[+-]\d{2}:\d{2})$") && reader.TryGetDateTimeOffset(out var value)) return value;
            throw new JsonException("Use an ISO date/time with an explicit UTC offset or Z.");
        }
        public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
        {
            if (value.HasValue) writer.WriteStringValue(value.Value); else writer.WriteNullValue();
        }
    }

    public record Readiness(bool ConfigurationReady, bool Executable, string[] Blockers);
    public record DiscountSummary(Guid Id, Guid OrganizationId, string Name, string Type, string Currency, string State, long Revision, bool Executable);
    public record DiscountView(Guid Id, Guid OrganizationId, string State, long Revision, ConfigurationInput Configuration, Readiness Readiness, long GlobalExclusionRevision, DateTime CreatedAt, DateTime UpdatedAt);
    public record VersionView(long Revision, string State, ConfigurationInput Configuration, Guid ActorId, DateTime CreatedAt);
    public record PolicyView(Guid OrganizationId, long Revision, Guid[] ProductIds);
    public record PolicyVersionView(long Revision, Guid[] ProductIds, Guid ActorId, DateTime CreatedAt);
    public record ProductReference(Guid Id, Guid CategoryId, bool Available);
    public record ReferenceCatalog(Guid[] StoreIds, Guid[] CategoryIds, ProductReference[] Products);
}
