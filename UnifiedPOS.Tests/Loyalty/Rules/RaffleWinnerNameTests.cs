using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Tests.Loyalty.Rules;

public class RaffleWinnerNameTests
{
    [Theory]
    [InlineData("Aisha", "Rowe", "Aisha R.")]
    [InlineData(" Marcus ", "thorne", "Marcus T.")]
    [InlineData("Aisha Rahman", null, "Aisha")]
    [InlineData("Mary Ann", "de la Cruz", "Mary D.")]
    [InlineData("Priya", null, "Priya")]
    [InlineData("Priya", "  ", "Priya")]
    [InlineData("Zoë", "Élan", "Zoë É.")]
    [InlineData(null, "Sethi", "A member")]
    [InlineData("  ", " ", "A member")]
    [InlineData("aisha@example.com", "Rowe", "A member")]
    [InlineData("713-555-0100", null, "A member")]
    [InlineData("R2D2", "Droid", "A member")]
    public void Raffle_winners_are_shown_to_other_members_by_first_name_and_last_initial(
        string? firstName, string? lastName, string expected) =>
        RaffleWinnerName.Public(firstName, lastName).Should().Be(expected);

    [Fact]
    public void A_last_name_that_does_not_start_with_a_letter_gives_no_initial()
    {
        RaffleWinnerName.Public("Dana", "\U0001F600Smith").Should().Be("Dana");
        RaffleWinnerName.Public("Dana", "4th").Should().Be("Dana");
    }
}
