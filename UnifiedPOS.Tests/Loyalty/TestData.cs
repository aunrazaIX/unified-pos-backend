using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Tests.Loyalty;

internal static class TestData
{
    public static ProgramSettingsSnapshot Defaults => ProgramSettingsSnapshot.Defaults;

    public static TimeZoneInfo Chicago => TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    /// <summary>A Chicago local time as an instant.</summary>
    public static DateTimeOffset Local(int year, int month, int day, int hour = 12, int minute = 0, int second = 0)
    {
        var local = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Chicago.GetUtcOffset(local));
    }

    public static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");
}
