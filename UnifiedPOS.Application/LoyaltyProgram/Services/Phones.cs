using PhoneNumbers;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Phone numbers are stored in E.164 (CLAUDE.md rule 9). Numbers without a country code are taken as US.</summary>
public static class Phones
{
    public const string DefaultRegion = "US";
    private static readonly PhoneNumberUtil _util = PhoneNumberUtil.GetInstance();

    /// <summary>The number in E.164 (<c>+13465550123</c>), or null when it isn't a valid phone number.</summary>
    public static string? ToE164(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }
        try
        {
            var number = _util.Parse(input, DefaultRegion);
            return _util.IsValidNumber(number) ? _util.Format(number, PhoneNumberFormat.E164) : null;
        }
        catch (NumberParseException)
        {
            return null;
        }
    }

    public static string Last4(string phoneE164) => phoneE164[^4..];
}
