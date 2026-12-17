using System.Globalization;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// Wording shown to customers: "points", "expires on", never "ledger", "lot" or "batch" (CLAUDE.md).
/// US English formatting regardless of the server culture.
/// </summary>
public static class CustomerText
{
    private static readonly CultureInfo _culture = CultureInfo.GetCultureInfo("en-US");

    public static string Points(int points) =>
        points == 1 ? "1 point" : $"{points.ToString("N0", _culture)} points";

    public static string Money(long cents) => (cents / 100m).ToString("C2", _culture);

    public static string Date(DateOnly date) => date.ToString("MMM d, yyyy", _culture);
}
