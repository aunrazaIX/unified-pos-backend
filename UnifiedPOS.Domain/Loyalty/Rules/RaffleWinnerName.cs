using System.Globalization;

namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <summary>
/// How other members see a raffle winner: the first word of the first name and the last initial ("Aisha R."). Names
/// are free text, so anything that could be contact details (an email, a phone number, any digit) shows as
/// "A member" instead (CLAUDE.md rule 9).
/// </summary>
public static class RaffleWinnerName
{
    public const string Anonymous = "A member";

    public static string Public(string? firstName, string? lastName)
    {
        var first = FirstWord(firstName);
        if (first is null || first.Contains('@') || first.Any(char.IsDigit))
        {
            return Anonymous;
        }
        var initial = FirstLetter(lastName);
        return initial is null ? first : $"{first} {initial}.";
    }

    private static string? FirstWord(string? text) =>
        text?.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();

    // A whole text element, so a name starting with an emoji or an accent pair is never cut in half.
    private static string? FirstLetter(string? text)
    {
        var word = FirstWord(text);
        if (word is null)
        {
            return null;
        }
        var element = StringInfo.GetNextTextElement(word);
        return char.IsLetter(element, 0) ? element.ToUpperInvariant() : null;
    }
}
