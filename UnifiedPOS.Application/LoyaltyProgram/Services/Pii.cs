namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Masks personal data for admin list views (CLAUDE.md rule 9).</summary>
public static class Pii
{
    /// <summary><c>+13465550123</c> becomes <c>***-***-0123</c>.</summary>
    public static string MaskPhone(string phoneE164) =>
        phoneE164.Length >= 4 ? $"***-***-{Phones.Last4(phoneE164)}" : "***";

    /// <summary><c>jane.doe@example.com</c> becomes <c>j***@example.com</c>.</summary>
    public static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
    }
}
