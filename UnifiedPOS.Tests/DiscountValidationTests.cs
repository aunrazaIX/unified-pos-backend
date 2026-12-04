using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Validation;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Tests;

public class DiscountValidationTests
{
    private static ConfigurationInput Basic() => new() { Name = "Offer", Benefit = new Percentage { BasisPoints = 1 } };
    private static void Invalid(ConfigurationInput input, string field) => Assert.Contains(field, Assert.Throws<FieldValidationException>(() => DiscountValidation.Normalize(input, "PKR")).Errors.Keys);

    [Theory]
    [InlineData(1, true)] [InlineData(10000000000L, true)] [InlineData(0, false)] [InlineData(-1, false)] [InlineData(10000000001L, false)]
    public void MinorUnitsAreBoundedIntegers(long amount, bool valid)
    {
        var input = Basic(); input.Benefit = new FixedCart { AmountMinor = amount };
        if (valid) Assert.Equal(amount, Assert.IsType<FixedCart>(DiscountValidation.Normalize(input, "PKR").Benefit).AmountMinor);
        else Invalid(input, "benefit.amountMinor");
    }
    [Theory]
    [InlineData(1, true)] [InlineData(10000, true)] [InlineData(0, false)] [InlineData(-1, false)] [InlineData(10001, false)]
    public void PercentagesHaveTwoDecimalPlacesAndPositiveBenefits(int basisPoints, bool valid)
    {
        var input = Basic(); input.Benefit = new Percentage { BasisPoints = basisPoints };
        if (valid) Assert.Equal(basisPoints, Assert.IsType<Percentage>(DiscountValidation.Normalize(input, "PKR").Benefit).BasisPoints);
        else Invalid(input, "benefit.basisPoints");
    }
    [Fact]
    public void DecimalPreviewValuesMustBeConvertedExactlyBeforeSending()
    {
        // 12.34 currency units -> 1234 minor units; 12.34% -> 1234 bps.
        var input = JsonSerializer.Deserialize<ConfigurationInput>("""{"name":"Offer","benefit":{"type":"fixed-item","amountMinor":1234}}""", JsonOptions)!;
        Assert.Equal(1234, Assert.IsType<FixedItem>(DiscountValidation.Normalize(input, "PKR").Benefit).AmountMinor);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ConfigurationInput>("""{"name":"Offer","benefit":{"type":"fixed-item","amountMinor":12.34}}""", JsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ConfigurationInput>("""{"name":"Offer","benefit":{"type":"percentage","basisPoints":12.345}}""", JsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ConfigurationInput>("""{"name":"Offer","benefit":{"type":"fixed-item","amountMinor":"12.34"}}""", JsonOptions));
    }
    [Theory]
    [InlineData("""{"name":"Offer","benefit":{"type":"unknown"}}""")]
    [InlineData("""{"name":"Offer","benefit":{"type":"percentage","basisPoints":1000,"arbitraryRule":5}}""")]
    [InlineData("""{"name":"Offer","benefit":{"type":"percentage","basisPoints":1000},"organizationExcludedProducts":[]}""")]
    public void UntypedOrUnknownBusinessFieldsAreRejected(string json) => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ConfigurationInput>(json, JsonOptions));

    [Fact]
    public void ScheduleInstantsRequireExplicitOffsetsAndPreserveTheInstant()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Availability>("""{"startsAt":"2026-12-04T09:00:00"}""", JsonOptions));
        var schedule = JsonSerializer.Deserialize<Availability>("""{"startsAt":"2026-12-04T09:00:00+05:00","endsAt":"2026-12-04T05:00:00Z"}""", JsonOptions)!;
        Assert.Equal(TimeSpan.FromHours(5), schedule.StartsAt!.Value.Offset);
        Assert.True(schedule.EndsAt > schedule.StartsAt);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ConfigurationInput>("""{"name":"Offer","benefit":{"type":"percentage","basisPoints":"1234"}}""", JsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Value>("""{"method":"amount","amountMinor":"1234"}""", JsonOptions));
    }

    [Fact]
    public void FreeBenefitsAreNormalizedWithoutMutatingTheRequest()
    {
        var input = Basic(); input.Benefit = new BuyGet { BuyQuantity = 2, RewardQuantity = 1, Reward = new() { Method = "free", AmountMinor = 500, BasisPoints = 100 } };
        var result = Assert.IsType<BuyGet>(DiscountValidation.Normalize(input, "PKR").Benefit);
        Assert.Equal(0, result.Reward.AmountMinor); Assert.Equal(0, result.Reward.BasisPoints);
        Assert.Equal(500, Assert.IsType<BuyGet>(input.Benefit).Reward.AmountMinor);
    }
    [Fact]
    public void OmittedLimitsAreUnrestrictedAndExplicitZeroIsRejected()
    {
        var input = Basic(); Assert.Null(DiscountValidation.Normalize(input, "PKR").Usage.TotalUses);
        input.Usage.TotalUses = 0; Invalid(input, "usage.totalUses");
        input.Usage.TotalUses = 2; input.Usage.UsesPerCustomer = 3; Invalid(input, "usage.usesPerCustomer");
        input.Usage = new(); input.Conditions.MinimumSpendMinor = 0; Invalid(input, "conditions.minimumSpendMinor");
        input.Conditions = new(); input.Conditions.MaximumSavingMinor = 0; Invalid(input, "conditions.maximumSavingMinor");
    }
    [Fact]
    public void TiersRejectDuplicateUnorderedMixedMethodsAndMoreThanTenRows()
    {
        var input = Basic(); var tiers = new QuantityTiers { Tiers = [new() { MinimumQuantity = 2, Value = new() { Method = "percentage", BasisPoints = 1000 } }, new() { MinimumQuantity = 2, Value = new() { Method = "percentage", BasisPoints = 2000 } }] }; input.Benefit = tiers;
        Invalid(input, "benefit.tiers[1].minimumQuantity");
        tiers.Tiers[1].MinimumQuantity = 1; Invalid(input, "benefit.tiers[1].minimumQuantity");
        tiers.Tiers[1].MinimumQuantity = 3; tiers.Tiers[1].Value = new() { Method = "price", AmountMinor = 100 }; Invalid(input, "benefit.tiers");
        tiers.Tiers = Enumerable.Range(1, 11).Select(x => new QuantityTier { MinimumQuantity = x, Value = new() { Method = "percentage", BasisPoints = 1000 } }).ToArray(); Invalid(input, "benefit.tiers");
        tiers.Tiers = tiers.Tiers.Take(10).ToArray(); Assert.IsType<QuantityTiers>(DiscountValidation.Normalize(input, "PKR").Benefit);
    }
    [Fact]
    public void SchedulesRejectInvalidZonesDateOrderAndOvernightWindows()
    {
        var input = Basic(); input.Availability.TimeZone = "invalid/timezone"; Invalid(input, "availability.timeZone");
        input.Availability.TimeZone = "Asia/Karachi"; input.Availability.StartsAt = DateTimeOffset.UtcNow; input.Availability.EndsAt = input.Availability.StartsAt; Invalid(input, "availability.endsAt");
        input.Availability.EndsAt = input.Availability.StartsAt.Value.AddHours(1); input.Availability.DailyStart = new(22, 0); input.Availability.DailyEnd = new(2, 0); Invalid(input, "availability.dailyEnd");
        input.Availability.DailyEnd = null; Invalid(input, "availability.dailyEnd");
        input.Availability.DailyStart = new(9, 0, 1); input.Availability.DailyEnd = new(17, 0); Invalid(input, "availability.dailyStart");
        input.Availability.DailyStart = new(9, 0); input.Availability.Weekdays = [7]; Invalid(input, "availability.weekdays");
        input.Availability.Weekdays = [0, 1, 1]; Assert.Equal(new[] { 0, 1 }, DiscountValidation.Normalize(input, "PKR").Availability.Weekdays);
    }
    [Fact]
    public void InvalidCouponAudienceAndContradictoryTargetsProduceFieldErrors()
    {
        var input = Basic(); input.Application = new() { Method = "coupon", Coupon = "not a coupon!" }; Invalid(input, "application.coupon");
        input.Application = new(); input.Audience = new() { Kind = "group", Notes = "A note is not membership proof" }; Invalid(input, "audience.reference");
        input.Audience = new(); var id = Guid.NewGuid(); input.Qualifying = new() { Mode = "products", ProductIds = [id], ExcludedProductIds = [id] }; Invalid(input, "qualifying");
        input.Qualifying = new() { Mode = "categories" }; Invalid(input, "qualifying.categoryIds");
        input.Qualifying = new(); input.Combination = new() { Mode = "combinable" }; Invalid(input, "combination.groups");
        input.Combination = new(); input.Benefit = new Bundle { Quantity = 2, PriceMinor = 100, Composition = "one-each" }; Invalid(input, "benefit.quantity");
    }
    [Fact]
    public void ModelHasTenantForeignKeysRevisionTokensUniqueCouponsAndImmutableHistoryIndices()
    {
        using var context = new POSContext(new DbContextOptionsBuilder<POSContext>().UseSqlServer().Options);
        var discount = context.Model.FindEntityType(typeof(DiscountConfiguration))!;
        Assert.True(discount.FindProperty(nameof(DiscountConfiguration.Revision))!.IsConcurrencyToken);
        Assert.Contains(discount.GetIndexes(), x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(["OrganizationId", "Coupon"]));
        var reference = context.Model.FindEntityType(typeof(DiscountReference))!;
        Assert.Equal(5, reference.GetForeignKeys().Count());
        Assert.All(reference.GetForeignKeys(), fk => { Assert.Contains(fk.Properties, p => p.Name == "OrganizationId"); Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior); });
        Assert.Contains(context.Model.FindEntityType(typeof(DiscountConfigurationVersion))!.GetIndexes(), x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(["DiscountId", "Revision"]));
    }
}
