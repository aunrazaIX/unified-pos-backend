using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UnifiedPOS.Domain.Loyalty;

namespace UnifiedPOS.Infrastructure.Databases.Loyalty;

/// <summary>Stores an enum as its snake_case text, e.g. <c>RafflePrize</c> as <c>raffle_prize</c>.</summary>
public sealed class EnumTextConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => EnumNames.ToText(value, false),
    text => EnumNames.Parse<TEnum>(text))
    where TEnum : struct, Enum
{
    public const int MaxLength = 32;
}

/// <summary>Stores an enum as upper-case snake_case text, e.g. <c>RafflePrize</c> as <c>RAFFLE_PRIZE</c>.</summary>
public sealed class UpperEnumTextConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => EnumNames.ToText(value, true),
    text => EnumNames.Parse<TEnum>(text))
    where TEnum : struct, Enum;
