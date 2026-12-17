using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Tests.Loyalty.TestData;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class LotAllocatorTests
{
    [Fact]
    public void BR_X05_soonest_expiry_first_then_oldest_earned()
    {
        var sameExpiry = Local(2027, 2, 1);
        var lots = new[]
        {
            new LotBalance(Id(1), 100, sameExpiry, Local(2026, 11, 5)),
            new LotBalance(Id(2), 100, sameExpiry, Local(2026, 11, 3)),
            new LotBalance(Id(3), 100, Local(2027, 1, 1), Local(2026, 11, 9)),
        };

        var allocation = LotAllocator.Allocate(lots, 250);

        allocation.Takes.Should().Equal(new LotTake(Id(3), 100), new LotTake(Id(2), 100), new LotTake(Id(1), 50));
    }

    [Fact]
    public void BR_X05_one_take_per_lot_touched()
    {
        var lots = new[] { new LotBalance(Id(1), 500, Local(2027, 1, 1), Local(2026, 10, 1)) };

        LotAllocator.Allocate(lots, 300).Takes.Should().ContainSingle().Which.Should().Be(new LotTake(Id(1), 300));
    }

    [Fact]
    public void BR_A01_removals_take_oldest_first()
    {
        var lots = new[]
        {
            new LotBalance(Id(2), 40, Local(2027, 3, 1), Local(2026, 12, 1)),
            new LotBalance(Id(1), 40, Local(2027, 2, 1), Local(2026, 11, 1)),
        };

        LotAllocator.Allocate(lots, 60).Takes.Should().Equal(new LotTake(Id(1), 40), new LotTake(Id(2), 20));
    }

    [Fact]
    public void BR_V05_never_takes_more_than_there_is()
    {
        var lots = new[]
        {
            new LotBalance(Id(1), 30, Local(2027, 1, 1), Local(2026, 10, 1)),
            new LotBalance(Id(2), 20, Local(2027, 2, 1), Local(2026, 11, 1)),
        };

        var allocation = LotAllocator.Allocate(lots, 80);

        allocation.Allocated.Should().Be(50);
        allocation.Shortfall.Should().Be(30);
    }

    [Fact]
    public void Preferred_lot_is_used_first()
    {
        var lots = new[]
        {
            new LotBalance(Id(1), 100, Local(2027, 1, 1), Local(2026, 10, 1)),
            new LotBalance(Id(2), 10, Local(2027, 3, 1), Local(2026, 12, 1)),
        };

        LotAllocator.Allocate(lots, 15, preferredLotId: Id(2)).Takes
            .Should().Equal(new LotTake(Id(2), 10), new LotTake(Id(1), 5));
    }

    [Fact]
    public void Empty_lots_and_zero_requests_take_nothing()
    {
        var lots = new[] { new LotBalance(Id(1), 0, Local(2027, 1, 1), Local(2026, 10, 1)) };

        LotAllocator.Allocate(lots, 0).Should().BeEquivalentTo(new LotAllocation([], 0));
        LotAllocator.Allocate(lots, 5).Shortfall.Should().Be(5);
    }

    [Fact]
    public void Negative_request_is_a_bug()
    {
        var act = () => LotAllocator.Allocate([], -1);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
