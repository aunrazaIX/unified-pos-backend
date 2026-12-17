namespace UnifiedPOS.Domain.Loyalty.Rules;

/// <summary>Expiry dates and reminder timing in the program time zone (BR-P01 to BR-P03).</summary>
public static class ExpiryCalculator
{
    private static readonly TimeOnly _endOfDay = new(23, 59, 59);

    /// <summary>BR-P01: end of day (23:59:59 local) on the local earn date + <paramref name="expiryDays"/>.</summary>
    public static DateTimeOffset ExpiresAt(DateTimeOffset earnedAt, int expiryDays, TimeZoneInfo timeZone) =>
        EndOfLocalDay(LocalDate(earnedAt, timeZone).AddDays(expiryDays), timeZone);

    /// <summary>BR-P02: a lot is due to expire once its expiry time has passed.</summary>
    public static bool IsExpired(DateTimeOffset expiresAt, DateTimeOffset now) => expiresAt < now;

    /// <summary>BR-P03: the local date the reminder for a lot is due.</summary>
    public static DateOnly ReminderDate(DateTimeOffset expiresAt, int reminderDaysBefore, TimeZoneInfo timeZone) =>
        LocalDate(expiresAt, timeZone).AddDays(-reminderDaysBefore);

    /// <summary>
    /// BR-P03: lots expiring at or before this instant are due a reminder today
    /// (end of the local day <paramref name="reminderDaysBefore"/> days from now).
    /// </summary>
    public static DateTimeOffset ReminderCutoff(DateTimeOffset now, int reminderDaysBefore, TimeZoneInfo timeZone) =>
        EndOfLocalDay(LocalDate(now, timeZone).AddDays(reminderDaysBefore), timeZone);

    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, timeZone).DateTime);

    /// <summary>23:59:59 on <paramref name="date"/> in <paramref name="timeZone"/>, as UTC.</summary>
    public static DateTimeOffset EndOfLocalDay(DateOnly date, TimeZoneInfo timeZone) =>
        LocalToUtc(date.ToDateTime(_endOfDay), timeZone);

    /// <summary>00:00 on <paramref name="date"/> in <paramref name="timeZone"/>, as UTC.</summary>
    public static DateTimeOffset StartOfLocalDay(DateOnly date, TimeZoneInfo timeZone) =>
        LocalToUtc(date.ToDateTime(TimeOnly.MinValue), timeZone);

    private static DateTimeOffset LocalToUtc(DateTime local, TimeZoneInfo timeZone)
    {
        // A local time skipped by a daylight-saving change does not exist: use the first valid time after it.
        while (timeZone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }
        return new DateTimeOffset(local, timeZone.GetUtcOffset(local)).ToUniversalTime();
    }
}
