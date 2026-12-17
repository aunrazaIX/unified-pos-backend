using System.Text;

namespace UnifiedPOS.Domain.Loyalty;

/// <summary>
/// The stored and JSON spelling of enum values: <c>StoreManager</c> is <c>store_manager</c>
/// (or <c>STORE_MANAGER</c> for ledger entry types), as written in docs/05-architecture.md.
/// </summary>
public static class EnumNames
{
    public static string ToSnakeCase(string pascalCase)
    {
        var builder = new StringBuilder(pascalCase.Length + 4);
        for (var i = 0; i < pascalCase.Length; i++)
        {
            var c = pascalCase[i];
            if (char.IsUpper(c) && i > 0)
            {
                builder.Append('_');
            }
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString();
    }

    public static string ToText<TEnum>(TEnum value, bool upperCase = false) where TEnum : struct, Enum
    {
        var text = ToSnakeCase(value.ToString());
        return upperCase ? text.ToUpperInvariant() : text;
    }

    public static bool TryParse<TEnum>(string? text, out TEnum value) where TEnum : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (string.Equals(ToSnakeCase(candidate.ToString()), text, StringComparison.OrdinalIgnoreCase))
            {
                value = candidate;
                return true;
            }
        }
        value = default;
        return false;
    }

    public static TEnum Parse<TEnum>(string text) where TEnum : struct, Enum =>
        TryParse<TEnum>(text, out var value)
            ? value
            : throw new FormatException($"'{text}' is not a valid {typeof(TEnum).Name}.");

    public static IReadOnlyList<string> AllTexts<TEnum>(bool upperCase = false) where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(v => ToText(v, upperCase)).ToList();
}
