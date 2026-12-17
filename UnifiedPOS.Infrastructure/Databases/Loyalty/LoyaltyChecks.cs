using UnifiedPOS.Domain.Loyalty;

namespace UnifiedPOS.Infrastructure.Databases.Loyalty;

/// <summary>SQL for check constraints, so the database refuses values the domain would never write.</summary>
internal static class LoyaltyChecks
{
    /// <summary>Case-insensitive collation for unique emails (BR-R02).</summary>
    public const string CaseInsensitiveCollation = "SQL_Latin1_General_CP1_CI_AS";

    public static string In<TEnum>(string column, bool upperCase = false) where TEnum : struct, Enum =>
        $"[{column}] IN ({string.Join(", ", EnumNames.AllTexts<TEnum>(upperCase).Select(t => $"'{t}'"))})";

    /// <summary>A JSON object or array: plain <c>ISJSON</c> rejects scalars such as <c>1</c> or <c>"text"</c>.</summary>
    public static string IsJson(string column) => $"ISJSON([{column}]) = 1";

    public static string IsJsonOrNull(string column) => $"[{column}] IS NULL OR ISJSON([{column}]) = 1";

    /// <summary>Any JSON value, scalars included (settings values such as <c>1</c>, <c>false</c>, <c>"monthly"</c>).</summary>
    public static string IsJsonValue(string column) => $"ISJSON([{column}], VALUE) = 1";

    public static string Name(string table, string what) => $"CK_{table}_{what}";
}
