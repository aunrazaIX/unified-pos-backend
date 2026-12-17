using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.API.Loyalty;

/// <summary>
/// snake_case JSON and enum values for the loyalty endpoints only; ledger entry types as EARN, REDEEM, and so on.
/// The formatters step aside for every other endpoint, which keeps the POS API's own JSON.
/// </summary>
public static class LoyaltyJson
{
    public static JsonSerializerOptions CreateOptions()
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        Configure(json);
        return json;
    }

    public static void Configure(JsonSerializerOptions json)
    {
        json.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        json.NumberHandling = JsonNumberHandling.Strict;
        json.Converters.Add(new JsonStringEnumConverter<LedgerEntryType>(JsonNamingPolicy.SnakeCaseUpper));
        json.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
    }

    public static IServiceCollection AddLoyaltyJson(this IServiceCollection services)
    {
        services.AddOptions<MvcOptions>().Configure<ILoggerFactory>((mvc, loggers) =>
        {
            var input = new JsonOptions();
            Configure(input.JsonSerializerOptions);
            mvc.InputFormatters.Insert(0, new LoyaltyJsonInputFormatter(input, loggers.CreateLogger<LoyaltyJsonInputFormatter>()));
            mvc.OutputFormatters.Insert(0, new LoyaltyJsonOutputFormatter(CreateOptions()));
        });
        return services;
    }

    /// <summary>"Lines[0].UnitPriceCents" becomes "lines[0].unit_price_cents".</summary>
    public static string FieldName(string path) =>
        string.Join('.', path.Split('.').Select(segment =>
        {
            var bracket = segment.IndexOf('[');
            var name = bracket < 0 ? segment : segment[..bracket];
            var index = bracket < 0 ? "" : segment[bracket..];
            return JsonNamingPolicy.SnakeCaseLower.ConvertName(name) + index;
        }));
}

internal sealed class LoyaltyJsonInputFormatter(JsonOptions options, ILogger<LoyaltyJsonInputFormatter> logger)
    : SystemTextJsonInputFormatter(options, logger)
{
    public override bool CanRead(InputFormatterContext context) => LoyaltyApiAttribute.AppliesTo(context.HttpContext) && base.CanRead(context);
}

internal sealed class LoyaltyJsonOutputFormatter(JsonSerializerOptions options) : SystemTextJsonOutputFormatter(options)
{
    public override bool CanWriteResult(OutputFormatterCanWriteContext context) =>
        LoyaltyApiAttribute.AppliesTo(context.HttpContext) && base.CanWriteResult(context);
}
