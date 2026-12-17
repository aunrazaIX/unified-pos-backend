using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Tests.Loyalty;

public class DomainBasicsTests
{
    [Theory]
    [InlineData(PointLotSource.RafflePrize, "raffle_prize")]
    [InlineData(CustomerStatus.Active, "active")]
    public void Enums_are_stored_as_documented_snake_case(Enum value, string text)
    {
        EnumNames.ToSnakeCase(value.ToString()).Should().Be(text);
    }

    [Fact]
    public void Ledger_entry_types_are_upper_case()
    {
        EnumNames.AllTexts<LedgerEntryType>(upperCase: true)
            .Should().Equal("EARN", "REDEEM", "EXPIRE", "ADJUST", "REVERSAL", "RAFFLE_PRIZE");
    }

    [Fact]
    public void Enum_text_parses_case_insensitively_and_rejects_unknown_values()
    {
        EnumNames.Parse<LedgerEntryType>("RAFFLE_PRIZE").Should().Be(LedgerEntryType.RafflePrize);
        EnumNames.TryParse<PointLotSource>("raffle_prize", out var source).Should().BeTrue();
        source.Should().Be(PointLotSource.RafflePrize);
        EnumNames.TryParse<PointLotSource>("owner", out _).Should().BeFalse();
        var act = () => EnumNames.Parse<PointLotSource>("owner");
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void Actors_record_staff_ids_only_for_staff()
    {
        var staffId = Guid.NewGuid();

        Actor.Staff(staffId).StaffId.Should().Be(staffId);
        Actor.Customer(staffId).StaffId.Should().BeNull();
        Actor.System.StaffId.Should().BeNull();
        Actor.System.Type.Should().Be(ActorType.System);
    }

    [Fact]
    public void Payable_before_points_is_gross_minus_discount()
    {
        var sale = new Transaction { PosRef = "SIM-TS101-1", GrossCents = 2000, DiscountCents = 200 };

        sale.PayableBeforePointsCents.Should().Be(1800);
    }

    [Fact]
    public void Domain_errors_carry_their_code()
    {
        var error = new DomainError(ErrorCodes.InsufficientPoints, "Not enough points.");

        error.Code.Should().Be("INSUFFICIENT_POINTS");
        error.Message.Should().Be("Not enough points.");
    }
}
