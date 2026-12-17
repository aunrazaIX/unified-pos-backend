using System.Security.Cryptography;

namespace UnifiedPOS.Domain.Loyalty;

/// <summary>
/// BR-R04: the public member code, <c>TS-</c> plus 8 characters without look-alikes (no 0/O/1/I).
/// The QR code encodes only this code.
/// </summary>
public static class MemberCode
{
    public const string Prefix = "TS-";
    public const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    public const int RandomLength = 8;
    public const int Length = 11;

    /// <summary>A new code from the cryptographic RNG. Callers retry on the rare unique-index collision.</summary>
    public static string Generate() => Generate(RandomNumberGenerator.GetInt32);

    /// <param name="nextIndex">Returns a random integer in [0, the argument).</param>
    public static string Generate(Func<int, int> nextIndex) =>
        string.Create(Length, nextIndex, static (span, next) =>
        {
            Prefix.CopyTo(span);
            for (var i = Prefix.Length; i < span.Length; i++)
            {
                span[i] = Alphabet[next(Alphabet.Length)];
            }
        });

    public static bool IsValid(string? code) =>
        code is { Length: Length }
        && code.StartsWith(Prefix, StringComparison.Ordinal)
        && code.AsSpan(Prefix.Length).IndexOfAnyExcept(Alphabet) < 0;

    /// <summary>Trims and upper-cases typed or scanned input; returns null when it is not a valid code.</summary>
    public static string? Normalize(string? input)
    {
        var code = input?.Trim().ToUpperInvariant();
        return IsValid(code) ? code : null;
    }
}
