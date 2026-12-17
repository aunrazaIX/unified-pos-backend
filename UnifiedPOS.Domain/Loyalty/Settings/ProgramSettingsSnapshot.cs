using System.Globalization;
using System.Text.Json;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Domain.Loyalty.Settings;

/// <summary>A local time window that may cross midnight, e.g. 21:00 to 08:00.</summary>
public sealed record QuietHours(TimeOnly Start, TimeOnly End)
{
    public bool Contains(TimeOnly time) =>
        Start <= End
            ? time >= Start && time < End
            : time >= Start || time < End;
}

public sealed record SettingError(string Key, string Message);

/// <summary>
/// Typed program settings with the defaults from docs/02-business-rules.md. Rows in <c>program_settings</c> override
/// the defaults key by key. Business code reads values from here, never from constants (CLAUDE.md rule 3).
/// </summary>
public sealed record ProgramSettingsSnapshot
{
    public const long MinPrizeCents = 5000;
    public const long MaxPrizeCents = 10000;
    private const string TimeFormat = "HH:mm";

    public static ProgramSettingsSnapshot Defaults { get; } = new();

    /// <summary>IANA id, e.g. <c>America/Chicago</c>.</summary>
    public string TimeZoneId { get; init; } = "America/Chicago";

    public int EarnPointsPerDollar { get; init; } = 1;
    public bool EarnIncludeTax { get; init; }
    public int RedeemPointsPerDollar { get; init; } = 100;
    public int RedeemMinPoints { get; init; } = 100;
    public int RedeemIncrementPoints { get; init; } = 100;
    public int ExpiryDays { get; init; } = 90;
    public int ExpiryReminderDaysBefore { get; init; } = 7;
    public RaffleFrequency RaffleFrequency { get; init; } = RaffleFrequency.Monthly;
    public int RafflePointsPerEntry { get; init; } = 100;
    public int RaffleWinnersPerDraw { get; init; } = 1;
    public long RafflePrizeCents { get; init; } = 5000;
    public PrizePayout RafflePrizePayout { get; init; } = PrizePayout.Points;
    public int PromoPushCooldownHours { get; init; } = 24;
    public QuietHours PromoQuietHours { get; init; } = new(new TimeOnly(21, 0), new TimeOnly(8, 0));
    public int GeofenceDefaultRadiusM { get; init; } = 200;
    public int RefundRestoreMinDays { get; init; } = 30;

    public TimeZoneInfo TimeZone => TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    public IReadOnlyList<SettingError> Validate()
    {
        var errors = new List<SettingError>();

        void Positive(string key, long value)
        {
            if (value <= 0)
            {
                errors.Add(new(key, "Must be a positive whole number."));
            }
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(TimeZoneId, out _))
        {
            errors.Add(new(SettingKeys.Timezone, $"Unknown time zone '{TimeZoneId}'."));
        }

        Positive(SettingKeys.EarnPointsPerDollar, EarnPointsPerDollar);
        Positive(SettingKeys.RedeemPointsPerDollar, RedeemPointsPerDollar);
        Positive(SettingKeys.RedeemMinPoints, RedeemMinPoints);
        Positive(SettingKeys.RedeemIncrementPoints, RedeemIncrementPoints);
        Positive(SettingKeys.ExpiryDays, ExpiryDays);
        Positive(SettingKeys.ExpiryReminderDaysBefore, ExpiryReminderDaysBefore);
        Positive(SettingKeys.RafflePointsPerEntry, RafflePointsPerEntry);
        Positive(SettingKeys.RaffleWinnersPerDraw, RaffleWinnersPerDraw);
        Positive(SettingKeys.PromoPushCooldownHours, PromoPushCooldownHours);
        Positive(SettingKeys.GeofenceDefaultRadiusM, GeofenceDefaultRadiusM);
        Positive(SettingKeys.RefundRestoreMinDays, RefundRestoreMinDays);

        if (RafflePrizeCents is < MinPrizeCents or > MaxPrizeCents)
        {
            errors.Add(new(SettingKeys.RafflePrizeCents, $"Must be between {MinPrizeCents} and {MaxPrizeCents}."));
        }

        if (RedeemMinPoints > 0 && RedeemIncrementPoints > 0 && RedeemMinPoints % RedeemIncrementPoints != 0)
        {
            errors.Add(new(SettingKeys.RedeemMinPoints, $"Must be a multiple of {SettingKeys.RedeemIncrementPoints}."));
        }

        return errors;
    }

    /// <summary>Throws <see cref="ErrorCodes.SettingInvalid"/> listing every invalid value.</summary>
    public ProgramSettingsSnapshot EnsureValid()
    {
        var errors = Validate();
        return errors.Count == 0
            ? this
            : throw new DomainError(
                ErrorCodes.SettingInvalid,
                string.Join(" ", errors.Select(e => $"{e.Key}: {e.Message}")));
    }

    /// <summary>
    /// Applies stored JSON values on top of <paramref name="baseline"/> (the defaults if omitted). Keys that are not
    /// present keep the baseline value. Does not validate ranges: call <see cref="EnsureValid"/>.
    /// </summary>
    public static ProgramSettingsSnapshot FromJsonValues(
        IReadOnlyDictionary<string, string> values, ProgramSettingsSnapshot? baseline = null)
    {
        var snapshot = baseline ?? Defaults;
        foreach (var (key, json) in values)
        {
            try
            {
                snapshot = Apply(snapshot, key, json);
            }
            catch (Exception e) when (e is JsonException or FormatException or ArgumentException)
            {
                throw new DomainError(ErrorCodes.SettingInvalid, $"{key}: '{json}' is not a valid value.");
            }
        }
        return snapshot;
    }

    /// <summary>Every setting as the JSON stored in <c>program_settings.value</c>.</summary>
    public IReadOnlyDictionary<string, string> ToJsonValues() => new Dictionary<string, string>
    {
        [SettingKeys.Timezone] = JsonSerializer.Serialize(TimeZoneId),
        [SettingKeys.EarnPointsPerDollar] = JsonSerializer.Serialize(EarnPointsPerDollar),
        [SettingKeys.EarnIncludeTax] = JsonSerializer.Serialize(EarnIncludeTax),
        [SettingKeys.RedeemPointsPerDollar] = JsonSerializer.Serialize(RedeemPointsPerDollar),
        [SettingKeys.RedeemMinPoints] = JsonSerializer.Serialize(RedeemMinPoints),
        [SettingKeys.RedeemIncrementPoints] = JsonSerializer.Serialize(RedeemIncrementPoints),
        [SettingKeys.ExpiryDays] = JsonSerializer.Serialize(ExpiryDays),
        [SettingKeys.ExpiryReminderDaysBefore] = JsonSerializer.Serialize(ExpiryReminderDaysBefore),
        [SettingKeys.RaffleFrequency] = JsonSerializer.Serialize(EnumNames.ToText(RaffleFrequency)),
        [SettingKeys.RafflePointsPerEntry] = JsonSerializer.Serialize(RafflePointsPerEntry),
        [SettingKeys.RaffleWinnersPerDraw] = JsonSerializer.Serialize(RaffleWinnersPerDraw),
        [SettingKeys.RafflePrizeCents] = JsonSerializer.Serialize(RafflePrizeCents),
        [SettingKeys.RafflePrizePayout] = JsonSerializer.Serialize(EnumNames.ToText(RafflePrizePayout)),
        [SettingKeys.PromoPushCooldownHours] = JsonSerializer.Serialize(PromoPushCooldownHours),
        [SettingKeys.PromoQuietHours] = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["start"] = PromoQuietHours.Start.ToString(TimeFormat, CultureInfo.InvariantCulture),
            ["end"] = PromoQuietHours.End.ToString(TimeFormat, CultureInfo.InvariantCulture),
        }),
        [SettingKeys.GeofenceDefaultRadiusM] = JsonSerializer.Serialize(GeofenceDefaultRadiusM),
        [SettingKeys.RefundRestoreMinDays] = JsonSerializer.Serialize(RefundRestoreMinDays),
    };

    private static ProgramSettingsSnapshot Apply(ProgramSettingsSnapshot s, string key, string json) => key switch
    {
        SettingKeys.Timezone => s with { TimeZoneId = Read<string>(json) },
        SettingKeys.EarnPointsPerDollar => s with { EarnPointsPerDollar = Read<int>(json) },
        SettingKeys.EarnIncludeTax => s with { EarnIncludeTax = Read<bool>(json) },
        SettingKeys.RedeemPointsPerDollar => s with { RedeemPointsPerDollar = Read<int>(json) },
        SettingKeys.RedeemMinPoints => s with { RedeemMinPoints = Read<int>(json) },
        SettingKeys.RedeemIncrementPoints => s with { RedeemIncrementPoints = Read<int>(json) },
        SettingKeys.ExpiryDays => s with { ExpiryDays = Read<int>(json) },
        SettingKeys.ExpiryReminderDaysBefore => s with { ExpiryReminderDaysBefore = Read<int>(json) },
        SettingKeys.RaffleFrequency => s with { RaffleFrequency = EnumNames.Parse<RaffleFrequency>(Read<string>(json)) },
        SettingKeys.RafflePointsPerEntry => s with { RafflePointsPerEntry = Read<int>(json) },
        SettingKeys.RaffleWinnersPerDraw => s with { RaffleWinnersPerDraw = Read<int>(json) },
        SettingKeys.RafflePrizeCents => s with { RafflePrizeCents = Read<long>(json) },
        SettingKeys.RafflePrizePayout => s with { RafflePrizePayout = EnumNames.Parse<PrizePayout>(Read<string>(json)) },
        SettingKeys.PromoPushCooldownHours => s with { PromoPushCooldownHours = Read<int>(json) },
        SettingKeys.PromoQuietHours => s with { PromoQuietHours = ReadQuietHours(json) },
        SettingKeys.GeofenceDefaultRadiusM => s with { GeofenceDefaultRadiusM = Read<int>(json) },
        SettingKeys.RefundRestoreMinDays => s with { RefundRestoreMinDays = Read<int>(json) },
        _ => throw new DomainError(ErrorCodes.SettingInvalid, $"Unknown setting '{key}'."),
    };

    private static T Read<T>(string json) =>
        JsonSerializer.Deserialize<T>(json) ?? throw new JsonException("Value is null.");

    private static QuietHours ReadQuietHours(string json)
    {
        var window = Read<Dictionary<string, string>>(json);
        return new QuietHours(ReadTime(window, "start"), ReadTime(window, "end"));
    }

    private static TimeOnly ReadTime(Dictionary<string, string> window, string name) =>
        window.TryGetValue(name, out var text)
            ? TimeOnly.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture)
            : throw new FormatException($"Missing '{name}'.");
}
